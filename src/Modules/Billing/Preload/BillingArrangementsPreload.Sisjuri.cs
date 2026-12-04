using System.Globalization;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// SISJURI v11's side of the arrangements Pre-load (docs/specs/billing-arrangements.md §8): there is no contract table, every billing
/// condition is a column of the Caso (<c>RCR.PASTA</c>), and Casos are grouped by pointers on it.
/// <list type="bullet">
/// <item>A group is the Casos of one Client with the same <c>decode(PASTAMAEFILHO, -1, decode(CONTRATO, -1, PASTA, CONTRATO), PASTAMAEFILHO)</c>;
/// its mother is the Caso the key names. A group of two or more Matters becomes one arrangement, legacy key
/// <c>ssjr.pasta:&lt;COD_CLIENTE&gt;/&lt;key&gt;</c>, billing the fees and success fees of every member, presented "as one Matter" under
/// the mother for a mother/child group. A Caso alone is billed by its Matter's own arrangement, which takes its settings.</item>
/// <item>A child of a mother/child group always rides the mother's arrangement (decided 2026-12-01). SISJURI billed each child with its own
/// Payors and only a contract group with the mother's (<c>BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql:22264-22270</c>): a child
/// whose Payors (Persons and shares) differ from the mother's gets the informational Data Issue <c>group-member-own-payors</c>.</item>
/// <item>Settings from the mother: Fee Type from the <c>TPCOB*</c> flags, currency (<c>MOEDA</c>), Payors (<c>SSJR.CAD_MULTIPAYER_PASTA</c>,
/// else <c>COD_ENDERECO</c> at 100%; shares in cents as for LegalDesk 12's rules) and invoice copies (<c>RCR.COPIAFATURA</c>) as
/// non-primary Invoice Contacts of the first Payor.</item>
/// <item>Services and expenses go to the arrangement of the Caso <c>PASTABELADO</c> / <c>PASTADESPESA</c> point at (−1: the fees
/// arrangement), and are not covered when <c>COBRARTABELADO = 2</c> / <c>DESPESAS = 3</c>. Each Caso's <c>DESCPADRAO</c> is its Matter discount.</item>
/// <item>Where LegalDesk 12 was the back-office (<c>LD_BACKOFFICE = L</c>), a Matter an active BackOffice rule bills stays with that rule;
/// elsewhere the rules never billed and are archived only (decided 2026-12-01, option 1B).</item>
/// </list>
/// Read a page of whole Clients at a time (groups never cross Clients); a few queries and one save per page, coverage moved by set
/// statements, nothing written when nothing changed. Reports carry codes and legacy keys only (ADR-0025).
/// </summary>
internal sealed partial class BillingArrangementsPreload
{
    public const string GroupSource = "ssjr.pasta";

    /// <summary>The reason a migrated Billing Stopped carries (BA §4.4).</summary>
    internal const string StoppedReason = "Cobrança encerrada no sistema anterior";
    private const string GroupEntity = "billing-group";
    private const string GroupedReason = "Caso faturado pelo agrupamento do SISJURI";
    private const string UngroupedReason = "Agrupamento desfeito no SISJURI";

    /// <summary>Casos per page, rounded up to whole Clients (500; a test lowers it to cross pages).</summary>
    internal static int CasosPerBatch { get; set; } = 500;

    /// <summary>
    /// The columns whose values become platform data. <c>IDIOMA</c> and <c>IDIOMA_CARTA_COB</c> are only compared between members (their
    /// codes aren't mapped to the platform's languages yet): archived only. The Misto, Valor mínimo and cap terms are mapped by
    /// <see cref="MethodTermsFor"/> (billing-methods-m3.md §6); their consumption and carried balance come with the emission slices.
    /// </summary>
    private static readonly IReadOnlyList<string> SisjuriColumns =
    [
        .. Columns("RCR.PASTA", "COD_CLIENTE", "PASTA", "PASTAMAEFILHO", "CONTRATO", "PASTABELADO", "PASTADESPESA", "COBRARTABELADO", "DESPESAS", "DESCPADRAO",
            "COD_ENDERECO", "MOEDA", "TITULO", "TPCOBHORA", "TPCOBFIXO", "TPCOBNCOBRAR", "TIPOCOBEXCE", "EXCEDENTEFIXO", "VALORLIMITEHORA", "PERCOBEXCEDENTE",
            "LIMHORADESC", "VALORBASE", "VALORATUALIZADO", "MOEDALIMITEHORA", "SALDOINICIALHORA", "VALORLIMITEFAT", "ENC_HONOR", "ENC_DESP", "ORGNCODIG"),
        // ORGNCODIG: the mother's Payor's own billing office (spec §8); a child's own rows are only compared (payor-billing-office-differs, a Problem).
        .. Columns("SSJR.CAD_MULTIPAYER_PASTA", "COD_CLIENTE", "PASTA", "COD_ENDERECO", "PERCENTUAL", "ORGNCODIG"),
        .. Columns("RCR.COPIAFATURA", "CFANCODCLIENTE", "CFANCODPASTA", "CFANCODENDERECO"),
        // SISJURI's instalments (prebill-emission.md §6.1.1); DATAATUALIZACAO, TIPO_FATURA and EXITO's success-fee rows wait for milestone 3.
        .. Columns("SSJR.FAT_CONDVENCIMENTOS", "COD_CLIENTE", "PASTA", "SEQUENCIA", "VALORBASE", "VALORATUALIZADO", "DATAVENCIMENTO", "DATAINICIAL", "DATAFINAL",
            "DESCRICAO", "SITUACAO", "APROVADO", "INSTRUCOES_REVISOR", "FATURA", "ORGNCODIG", "WONCODIGO", "EXITO"),
        .. Columns("SSJR.CONDVENCIMENTOS_FATURA", "COD_CLIENTE", "PASTA", "SEQUENCIA", "FATURA", "ORGNCODIG", "VALIDA"),
        .. Columns("SSJR.CONDVENCIMENTOS_MINUTA", "COD_CLIENTE", "PASTA", "SEQUENCIA", "MINUTA", "ORGNCODIG", "VALIDA"),
        "RCR.PASTA.MOEDACOND",
        // The mother's fixed-fee terms and their correction (billing-methods-m3b.md §6.1); VALORATUALIZADO and DATAATUALIZACAO are compared, not mapped.
        .. Columns("RCR.PASTA", "PERCOBFIXO", "DATAREFINI", "DATAREFFIM", "DATA_VENC", "DATA_BASE", "TIPOCORRECAO", "INDICECONV", "TABELACONV", "PERCORRECAO",
            "PARCELAFIXA", "FINALCASO", "DESCRICAORELAT"),
    ];

    /// <summary>The Matter codes this part raises and syncs on the Matters it takes (every Billing Pre-load code but the rules' coverage ones).</summary>
    private static bool GroupOwns(string code) => code is not (CoverageConflict or ArrangementCreated or LegacyRuleNotApplied or CoverageLeftOnRule) && MatterPayorIssues.RaisedByBillingPreload.Contains(code);

    /// <summary>Maps SISJURI's groups; returns the legacy ids of the Matters it took (their Billing issues are its own).</summary>
    private async Task<HashSet<string>> GroupsAsync(PreloadContext context, string s, IReadOnlySet<string> ruleMatters, CancellationToken ct)
    {
        var handled = new HashSet<string>(StringComparer.Ordinal);
        var present = await SisjuriTablesAsync(context, ct);
        if (!present.Contains("RCR.PASTA"))
        {
            return handled; // LegalDesk 12 without SISJURI
        }

        var report = context.Report.For(GroupEntity);
        report.RowForRow = false; // arrangements are groups of Casos
        await LoadCorrectionReferencesAsync(context, ct);
        var codes = new LegacyCodes(context.Source); // one per run: each Client read once
        var feeTypes = context.DryRun ? [] : await db.FeeTypes.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id, StringComparer.OrdinalIgnoreCase, ct);
        _offices ??= await LegacyOffices.LoadAsync(context, referenceLists, context.DryRun, ct);

        // Pages of whole Clients of at least CasosPerBatch Casos, each read by its own short query (no cursor held across the run).
        var pages = new List<List<string>>();
        var page = new List<string>();
        var size = 0L;
        await foreach (var values in context.Source.QueryAsync("SELECT p.cod_cliente, COUNT(*) AS n FROM rcr.pasta p GROUP BY p.cod_cliente ORDER BY p.cod_cliente", ct))
        {
            page.Add(Text(values, "COD_CLIENTE")!);
            size += Convert.ToInt64(values["N"], CultureInfo.InvariantCulture);
            if (size >= CasosPerBatch)
            {
                pages.Add(page);
                (page, size) = ([], 0);
            }
        }

        if (page.Count > 0)
        {
            pages.Add(page);
        }

        foreach (var clients in pages)
        {
            var batch = new List<Caso>();
            await foreach (var values in context.Source.QueryAsync($"""
                SELECT p.cod_cliente, p.pasta, p.pastamaefilho, p.contrato, p.pastabelado, p.pastadespesa, p.cobrartabelado, p.despesas, p.descpadrao,
                       p.cod_endereco, p.moeda, p.idioma, p.idioma_carta_cob, p.titulo, p.tpcobhora, p.tpcobfixo, p.tpcobncobrar, p.tipocobexce,
                       p.excedentefixo, p.valorlimitehora, p.percobexcedente, p.limhoradesc, p.valorbase, p.valoratualizado, p.moedalimitehora,
                       p.saldoinicialhora, p.valorlimitefat, p.enc_honor, p.enc_desp, p.moedacond, p.percobfixo, p.orgncodig,
                       TO_CHAR(p.datarefini, 'YYYY-MM-DD') AS datarefini, TO_CHAR(p.datareffim, 'YYYY-MM-DD') AS datareffim,
                       TO_CHAR(p.data_venc, 'YYYY-MM-DD') AS data_venc, TO_CHAR(p.data_base, 'YYYY-MM-DD') AS data_base,
                       TO_CHAR(p.dataatualizacao, 'YYYY-MM-DD') AS dataatualizacao, p.tipocorrecao, p.indiceconv, p.tabelaconv, p.percorrecao,
                       p.parcelafixa, p.finalcaso, p.descricaorelat
                FROM rcr.pasta p
                WHERE p.cod_cliente IN ({InList(clients)})
                ORDER BY p.cod_cliente, p.pasta
                """, ct))
            {
                report.CountRead();
                batch.Add(Caso.Read(values));
            }

            await GroupBatchAsync(context, codes, s, report, batch, present, ruleMatters, feeTypes, handled, ct);
        }

        return handled;
    }

    private static async Task<HashSet<string>> SisjuriTablesAsync(PreloadContext context, CancellationToken ct)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var values in context.Source.QueryAsync("""
            SELECT owner, table_name FROM all_tables
            WHERE (owner = 'RCR' AND table_name IN ('PASTA', 'COPIAFATURA')) OR (owner = 'SSJR' AND table_name = 'CAD_MULTIPAYER_PASTA')
            """, ct))
        {
            found.Add($"{Text(values, "OWNER")}.{Text(values, "TABLE_NAME")}");
        }

        return found;
    }

    /// <summary>One page of whole Clients: their groups, arrangements, coverage, discounts and Data Issues.</summary>
    private async Task GroupBatchAsync(
        PreloadContext context, LegacyCodes codes, string s, EntityReport report, List<Caso> batch, HashSet<string> present, IReadOnlySet<string> ruleMatters,
        Dictionary<string, Guid> feeTypes, HashSet<string> handled, CancellationToken ct)
    {
        if (batch.Count == 0)
        {
            return;
        }

        var clientTexts = batch.Select(c => c.ClientText).Distinct(StringComparer.Ordinal).ToList();

        // The LegalDesk 12 Matter of each Caso, by (client, code) as its sync filed it; a code twice is ambiguous and left alone.
        // Codes compared normalised on both sides, LegalDesk 12's numeric columns first (LegacyCodes).
        var legacyMatters = await codes.CasosAsync(batch.Select(c => (c.ClientText, c.PastaText)), ct);

        var byKey = batch.ToDictionary(c => c.Key, StringComparer.Ordinal);
        var legacyOf = new Dictionary<string, string>(StringComparer.Ordinal); // Caso key → LegalDesk 12 id_caso
        var excluded = new Dictionary<string, string>(StringComparer.Ordinal); // Caso key → why it has no Matter here
        foreach (var caso in batch)
        {
            var why = !legacyMatters.TryGetValue(caso.Key, out var ids) ? "casosWithoutMatter"
                : ids.Count > 1 ? "casosWithAmbiguousMatter"
                : ruleMatters.Contains(ids[0]) ? "casosInLegacyRules" // an active LegalDesk 12 BackOffice rule bills it
                : null;
            if (why is null)
            {
                legacyOf[caso.Key] = ids![0];
            }
            else
            {
                excluded[caso.Key] = why;
                report.Count(why);
            }
        }

        // Payor rows and invoice copies of the page's Casos.
        var payorRows = new Dictionary<string, List<(string Address, decimal Share)>>(StringComparer.Ordinal);
        var payorOffices = new Dictionary<string, List<(string Address, long Office)>>(StringComparer.Ordinal); // a Payor's own billing office, when set
        if (present.Contains("SSJR.CAD_MULTIPAYER_PASTA"))
        {
            await foreach (var values in context.Source.QueryAsync(
                $"SELECT m.cod_cliente, m.pasta, m.cod_endereco, m.percentual, m.orgncodig FROM ssjr.cad_multipayer_pasta m WHERE m.cod_cliente IN ({InList(clientTexts)}) ORDER BY m.cod_cliente, m.pasta, m.cod_endereco", ct))
            {
                var key = CasoKey(Text(values, "COD_CLIENTE")!, Text(values, "PASTA")!);
                var share = values.GetValueOrDefault("PERCENTUAL") is { } v and not DBNull ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : 0m;
                var address = AddressRef(Text(values, "COD_CLIENTE")!, Text(values, "COD_ENDERECO")!);
                (payorRows.TryGetValue(key, out var list) ? list : payorRows[key] = []).Add((address, share));
                if (values.GetValueOrDefault("ORGNCODIG") is { } o and not DBNull)
                {
                    (payorOffices.TryGetValue(key, out var offices) ? offices : payorOffices[key] = []).Add((address, Convert.ToInt64(o, CultureInfo.InvariantCulture)));
                }
            }
        }

        var copies = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (present.Contains("RCR.COPIAFATURA"))
        {
            await foreach (var values in context.Source.QueryAsync(
                $"SELECT f.cfancodcliente, f.cfancodpasta, f.cfancodendereco FROM rcr.copiafatura f WHERE f.cfancodcliente IN ({InList(clientTexts)}) ORDER BY f.cfancodcliente, f.cfancodpasta, f.cfacdescricao", ct))
            {
                var key = CasoKey(Text(values, "CFANCODCLIENTE")!, Text(values, "CFANCODPASTA")!);
                (copies.TryGetValue(key, out var list) ? list : copies[key] = []).Add(AddressRef(Text(values, "CFANCODCLIENTE")!, Text(values, "CFANCODENDERECO")!));
            }
        }

        // Each Caso's Payors as the legacy keeps them: the multipayer rows, else its main address at 100%.
        List<(string Address, decimal Share)> LegacyPayors(Caso c) =>
            payorRows.TryGetValue(c.Key, out var rows) && rows.Count > 0 ? rows : c.Address is { } a ? [(AddressRef(c.ClientText, a), 100m)] : [];

        // The LegalDesk 12 Person behind each address (CAD_CLIENTEPAGADOR, coded <client>/<address> by the sync) and the stand-in contact
        // Persons the sync filed copies under (<client>/<address>C): legacy data, so the Readiness Scan compares Payors the same way.
        var addressRefs = batch.SelectMany(c => LegacyPayors(c).Select(p => p.Address).Concat(copies.GetValueOrDefault(c.Key) ?? [])).Distinct(StringComparer.Ordinal).ToList();
        var payorPersons = new Dictionary<string, string>(StringComparer.Ordinal); // address ref → LegalDesk 12 id_pessoa
        var standIns = new Dictionary<string, string>(StringComparer.Ordinal); // address ref → stand-in contact id_pessoa
        foreach (var chunk in addressRefs.Chunk(1000))
        {
            await foreach (var values in context.Source.QueryAsync($"SELECT g.codigo, g.id_pessoa_pagador FROM {s}.cad_clientepagador g WHERE g.codigo IN ({InList(chunk)})", ct))
            {
                payorPersons.TryAdd(Text(values, "CODIGO")!, Text(values, "ID_PESSOA_PAGADOR")!);
            }

            await foreach (var values in context.Source.QueryAsync($"SELECT p.codigo, p.id_pessoa FROM {s}.cad_pessoa p WHERE p.codigo IN ({InList(chunk.Select(c => c + "C"))})", ct))
            {
                standIns.TryAdd(Text(values, "CODIGO")![..^1], Text(values, "ID_PESSOA")!);
            }
        }

        string LegacyPerson(string address) => payorPersons.GetValueOrDefault(address) ?? $"?{address}";
        string PayorKey(Caso c) => string.Join(",", LegacyPayors(c).Select(p => $"{LegacyPerson(p.Address)}:{p.Share.ToString("0.#######", CultureInfo.InvariantCulture)}").Order(StringComparer.Ordinal));

        var findings = new Dictionary<string, List<(string Code, string? Value)>>(StringComparer.Ordinal); // Caso key → findings
        void Find(string caso, string code, string? value) => (findings.TryGetValue(caso, out var list) ? list : findings[caso] = []).Add((code, value));

        // Groups of Casos with a Matter; the mother is the Caso the key names (else the first member).
        var groups = new List<Group>();
        foreach (var raw in batch.GroupBy(c => (c.Client, c.Group)))
        {
            var mother = byKey.GetValueOrDefault(CasoKey(raw.Key.Client, raw.Key.Group)) ?? raw.First();
            var members = raw.Where(c => legacyOf.ContainsKey(c.Key)).ToList();
            var motherChild = raw.Any(c => c.MotherChild);
            if (motherChild && members.Count > 1)
            {
                // A child always rides its mother's arrangement (decided by the product owner 2026-12-01). SISJURI billed each Caso of a
                // mother/child group with its own Payors (00 - Atualizacao.sql:22264-22270): a child whose Payors differ from the
                // mother's is flagged with its own legacy Payors (address codes and shares, no names) for the firm to review.
                var motherPayors = PayorKey(mother);
                foreach (var child in members.Where(m => m != mother && PayorKey(m) != motherPayors))
                {
                    Find(child.Key, MatterPayorIssues.GroupMemberOwnPayors,
                        string.Join(", ", LegacyPayors(child).Select(p => $"{p.Address}:{p.Share.ToString("0.#######", CultureInfo.InvariantCulture)}")));
                }
            }

            if (members.Count == 0)
            {
                continue;
            }

            if (members.Count > 1 && excluded.TryGetValue(mother.Key, out var why))
            {
                foreach (var member in members)
                {
                    Find(member.Key, MatterPayorIssues.GroupMotherNotMigrated, $"{mother.ClientText}/{mother.PastaText}: {why}");
                }
            }

            groups.Add(new Group(raw.Key.Client, raw.Key.Group, members.Count > 1 ? mother : members[0], members, motherChild && members.Count > 1));
        }

        var groupOf = groups.SelectMany(g => g.Members.Select(m => (m.Key, g))).ToDictionary(x => x.Key, x => x.g, StringComparer.Ordinal);

        // A member whose currency or languages (and, in a contract group, Payors) differ from the mother's (spec §8, example 16).
        foreach (var group in groups.Where(g => g.Members.Count > 1))
        {
            var mother = Signature(group.Mother, group.MotherChild ? null : PayorKey(group.Mother));
            foreach (var member in group.Members.Where(m => m != group.Mother))
            {
                var differs = Signature(member, group.MotherChild ? null : PayorKey(member)).Where(kv => mother.GetValueOrDefault(kv.Key) != kv.Value).Select(kv => $"{kv.Key}={kv.Value}").ToList();
                if (differs.Count > 0)
                {
                    Find(member.Key, MatterPayorIssues.MemberDiffers, string.Join("; ", differs));
                }
            }
        }

        // Legacy Payor findings of each group's mother, as the Readiness Scan can see them: shares not adding up to 100, a Person twice.
        foreach (var group in groups)
        {
            var legacy = LegacyPayors(group.Mother);
            if (legacy.Count > 0 && Math.Abs(legacy.Sum(p => p.Share) - 100m) >= 0.00001m)
            {
                Find(group.Mother.Key, MatterPayorIssues.PayorSharesNot100, legacy.Sum(p => p.Share).ToString("0.#######", CultureInfo.InvariantCulture));
            }

            if (legacy.GroupBy(p => LegacyPerson(p.Address), StringComparer.Ordinal).Any(g => g.Count() > 1))
            {
                Find(group.Mother.Key, MatterPayorIssues.PayorRepeated, string.Join(", ", legacy.Select(l => l.Address)));
            }

            // A Payor billed from an office of its own (SISJURI's pd_multipayer takes nvl(payor's ORGNCODIG, pré-fatura's) and numbers that
            // Payor's invoice in its office's series, "02 - Objetos BCSFaturamento Versao Atual.sql":14673, 14947-14952): the mother's Payor
            // rows become the arrangement's Payors with that office as their own billing office (spec §8, PayorOfficeOf). One whose office
            // wasn't brought over can't: its draft would be numbered in another office's series, so it is a Problem twice over (the office,
            // billing-office-not-migrated; and payor-billing-office-differs, which holds the Cutover, owner decision 2026-12-04), with the
            // Data Issue on every member (the mother's Payors are the arrangement's). In a mother/child group, which SISJURI billed Caso by
            // Caso with each one's own Payors, a child's own row whose office differs from the one its Payor bills from here (the mother's row
            // for the same address, else the mother's office) can't be represented either: the child bills with the mother's Payors (owner
            // decision 2026-12-01), so that Payor's documents for the child would take another office's series. Also a Problem (owner
            // decision 2026-12-04), with the Data Issue on that child.
            static string Show((string Address, long Office) p) => $"{p.Address}:ORGNCODIG={p.Office.ToString(CultureInfo.InvariantCulture)}";
            var motherRows = payorOffices.GetValueOrDefault(group.Mother.Key) ?? [];
            var unmapped = new List<string>();
            foreach (var row in motherRows.Where(r => r.Office != group.Mother.BillingOffice))
            {
                if (!BillingOffice(report, group.Mother.Key, row.Office.ToString(CultureInfo.InvariantCulture), _offices!.ByNumber(row.Office, context.DryRun)).Known)
                {
                    unmapped.Add(Show(row));
                }
            }

            var childDiffers = false;

            foreach (var member in group.Members)
            {
                var values = unmapped;
                if (group.MotherChild && member != group.Mother)
                {
                    var childRows = (payorOffices.GetValueOrDefault(member.Key) ?? [])
                        .Where(r => r.Office != (motherRows.Where(m => m.Address == r.Address).Select(m => (long?)m.Office).FirstOrDefault() ?? group.Mother.BillingOffice));
                    var childOwn = childRows.Select(Show).ToList();
                    childDiffers |= childOwn.Count > 0;
                    values = [.. unmapped.Concat(childOwn).Distinct(StringComparer.Ordinal)];
                }

                if (values.Count > 0)
                {
                    Find(member.Key, MatterPayorIssues.PayorBillingOfficeDiffers, string.Join(", ", values));
                }
            }

            if (unmapped.Count > 0 || childDiffers)
            {
                report.Problem(MatterPayorIssues.PayorBillingOfficeDiffers, group.Mother.Key);
            }
        }

        // Matter discounts (DESCPADRAO, two decimals, −99.99 to 100).
        foreach (var caso in batch.Where(c => legacyOf.ContainsKey(c.Key) && c.Discount is { } d && d != 0m && (d < -99.99m || d > 100m)))
        {
            Find(caso.Key, MatterPayorIssues.MatterDiscountInvalid, caso.Discount!.Value.ToString("0.#######", CultureInfo.InvariantCulture));
        }

        Add(report, "groups", groups.Count(g => g.Members.Count > 1));
        if (context.DryRun)
        {
            foreach (var group in groups)
            {
                report.Count(group.Members.Count > 1 ? "groupsToCreate" : "casosAlone");
                if (_sisjuriCurrencies.Unmapped(group.Mother.Currency) || _sisjuriCurrencies.Unmapped(group.Mother.CapCurrency))
                {
                    report.Problem(LegacyCurrencies.NotIso, group.Mother.Key); // as the Pre-load will (the scan predicts Indicators' mapping)
                }

                // The billing office: one the legacy has no office for is a Problem already (the scan can't see Legal's Offices yet).
                if (group.Mother.BillingOffice is not { } number
                    || !BillingOffice(report, group.Mother.Key, number.ToString(CultureInfo.InvariantCulture), _offices!.ByNumber(number, dryRun: true)).Known)
                {
                    _scanWithoutOffice++;
                }

                foreach (var member in group.Members.Where(m => legacyOf.ContainsKey(m.Key)))
                {
                    _scanGroupMatters.Add(legacyOf[member.Key]); // billed by this group, not by its own arrangement
                }

                // The fixed-fee terms' Data Issues, as the Pre-load will raise them (indexes: the codes the Indicators Pre-load will bring).
                foreach (var (issue, value) in FixedTermsFor(group.Mother, FeeTypeFor(group.Mother)).Issues)
                {
                    Find(group.Mother.Key, issue, value);
                }
            }

            ReportFindings(report, findings);
            return;
        }

        // The platform's side: Matters, Clients and Persons by legacy key.
        var matterIds = await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter, legacyOf.Values.ToList(), ct);
        var summaries = await matters.GetAsync(matterIds.Values.ToList(), ct);
        var clientPersons = await clients.GetAsync(summaries.Values.Select(m => m.ClientId).Distinct().ToList(), ct);
        var personIds = await persons.FindByLegacyIdsAsync(LegalLegacySources.Person, payorPersons.Values.Concat(standIns.Values).Distinct(StringComparer.Ordinal).ToList(), ct);
        Guid? PersonOf(string address) => payorPersons.TryGetValue(address, out var legacy) && personIds.TryGetValue(legacy, out var id) ? id : null;
        Guid? AddresseeOf(string address) => standIns.TryGetValue(address, out var legacy) && personIds.TryGetValue(legacy, out var id) ? id : PersonOf(address);

        // A Payor row's own billing office (CAD_MULTIPAYER_PASTA.ORGNCODIG through CAD_ESCRITORIO.CODIGO, spec §8): only when set, other than
        // the Caso's own (which the arrangement already bills from: no override, as SISJURI's nvl) and brought over (else reported above).
        Guid? PayorOfficeOf(Caso caso, string address) =>
            payorOffices.GetValueOrDefault(caso.Key)?.Where(p => p.Address == address).Select(p => (long?)p.Office).FirstOrDefault() is { } number
            && number != caso.BillingOffice && _offices!.ByNumber(number, dryRun: false) is ({ } office, true) ? office : null;
        var copyAddressees = groups.SelectMany(g => copies.GetValueOrDefault(g.Mother.Key) ?? []).Select(AddresseeOf).OfType<Guid>().Distinct().ToList();
        var mainAddresses = copyAddressees.Count == 0 ? new Dictionary<Guid, Guid>()
            : (await persons.AddressesAsync(copyAddressees, ct)).Where(a => a.Value.Any(x => x.Main)).ToDictionary(a => a.Key, a => a.Value.First(x => x.Main).Id);

        // Existing arrangements: the groups' by legacy key, the Matters' own by theirs.
        var groupKeys = groups.Where(g => g.Members.Count > 1).Select(g => g.LegacyKey).ToList();
        var existing = new Dictionary<string, BillingArrangement>(StringComparer.Ordinal);
        foreach (var chunk in groupKeys.Chunk(500))
        {
            var keys = chunk.ToList();
            foreach (var a in await db.Arrangements.Where(a => a.LegacySource == GroupSource && keys.Contains(a.LegacyId!)).ToListAsync(ct))
            {
                existing[a.LegacyId!] = a;
            }
        }

        var own = new Dictionary<string, BillingArrangement>(StringComparer.Ordinal); // LegalDesk 12 id_caso → own arrangement
        foreach (var chunk in legacyOf.Values.Chunk(500))
        {
            var keys = chunk.ToList();
            foreach (var a in await db.Arrangements.Where(a => a.LegacySource == LegalLegacySources.Matter && keys.Contains(a.LegacyId!)).ToListAsync(ct))
            {
                own[a.LegacyId!] = a;
            }
        }

        var missing = groups.Count(g => g.Members.Count > 1 && !existing.ContainsKey(g.LegacyKey));
        var nextCode = missing > 0 ? await db.NextRangeAsync(BillingArrangementService.CodeCounter, missing, ct) : 0;
        var now = clock.Now;
        var arrangementOf = new Dictionary<string, Guid>(StringComparer.Ordinal); // Caso key → the arrangement billing its fees
        var touched = new HashSet<Guid>();
        foreach (var group in groups)
        {
            var members = group.Members.Where(m => matterIds.ContainsKey(legacyOf[m.Key])).ToList();
            if (members.Count == 0)
            {
                continue; // Legal's step reported the Matters
            }

            var mother = group.Mother;
            var motherMatter = summaries.GetValueOrDefault(matterIds.GetValueOrDefault(legacyOf.GetValueOrDefault(mother.Key) ?? "")) ?? summaries[matterIds[legacyOf[members[0].Key]]];
            if (!clientPersons.TryGetValue(motherMatter.ClientId, out var client))
            {
                continue;
            }

            // Payors from the mother, in cents (the leftover cent to the largest share). With none brought over, or a Person twice (never
            // merged), the arrangement's Payors are left as they are: the Matter's own keeps Legal's Payor, a new group takes its mother's.
            var legacy = LegacyPayors(mother);
            var known = new List<(Guid Person, decimal Share, Guid? Office)>();
            foreach (var (address, share) in legacy)
            {
                if (PersonOf(address) is { } person)
                {
                    known.Add((person, share, PayorOfficeOf(mother, address)));
                }
                else
                {
                    Find(mother.Key, MatterPayorIssues.PayorNotMigrated, address);
                }
            }

            if (known.Count > 0 && Math.Abs(known.Sum(k => k.Share) - 100m) >= 0.00001m)
            {
                Find(mother.Key, MatterPayorIssues.PayorSharesNot100, known.Sum(k => k.Share).ToString("0.#######", CultureInfo.InvariantCulture));
            }

            var repeated = known.GroupBy(k => k.Person).Any(g => g.Count() > 1);
            var shares = known.Count == 0 || repeated ? null : CentShares(known);
            if (shares is not null)
            {
                // Invoice copies: non-primary Invoice Contacts of the first Payor (the largest share), at the addressee's main address.
                var first = shares.OrderByDescending(p => p.Share).First();
                var contacts = new List<InvoiceContactData> { new(first.PersonId, Primary: true) };
                foreach (var address in copies.GetValueOrDefault(mother.Key) ?? [])
                {
                    if (AddresseeOf(address) is not { } addressee)
                    {
                        Find(mother.Key, MatterPayorIssues.InvoiceCopyNotMigrated, address);
                    }
                    else if (contacts.All(c => c.PersonId != addressee))
                    {
                        contacts.Add(new(addressee, AddressId: mainAddresses.TryGetValue(addressee, out var main) ? main : null));
                    }
                }

                shares = [.. shares.Select(p => ReferenceEquals(p, first) ? p with { Contacts = contacts } : p)];
            }

            var feeType = FeeTypeFor(mother) is { } code && feeTypes.TryGetValue(code, out var type) ? type : (Guid?)null;
            // The Caso's currency through Indicators' legacy currencies (R → BRL); none with an ISO code: kept as it is (a new group the
            // firm's default, as a placeholder), with a Data Issue on its Matters and a Problem, never a guess.
            var currency = _sisjuriCurrencies.IsoFor(mother.Currency);
            // Fixed-fee terms with their correction (billing-methods-m3b.md §6.1): with the correction mapped the base is VALORBASE (the
            // platform corrects it), so a Misto allowance takes it too instead of SISJURI's stored VALORATUALIZADO.
            var fixedTerms = FixedTermsFor(mother, FeeTypeFor(mother));
            foreach (var (issue, value) in fixedTerms.Issues)
            {
                Find(mother.Key, issue, value);
            }

            if (fixedTerms.Stale is { } stale)
            {
                report.Warning("correction-stale-legacy", mother.Key);
                context.Progress($"billing.arrangements: correction-stale-legacy {mother.Key}: {stale}");
            }

            var terms = MethodTermsFor(mother with { CapCurrency = _sisjuriCurrencies.IsoFor(mother.CapCurrency), UpdatedBase = fixedTerms.Corrected ? null : mother.UpdatedBase },
                FeeTypeFor(mother)) with
            { FixedFee = fixedTerms.Terms };
            if (terms.Invalid is { } invalidTerms)
            {
                Find(mother.Key, MatterPayorIssues.MethodTermsInvalid, invalidTerms);
            }

            // The billing office from the mother's ORGNCODIG (spec §8), never the Matter's Office (PASTA.ESCRITORIO): none, or one not
            // brought over, keeps the arrangement's.
            var billingOffice = mother.BillingOffice is { } officeNumber
                ? BillingOffice(report, mother.Key, officeNumber.ToString(CultureInfo.InvariantCulture), _offices!.ByNumber(officeNumber, dryRun: false)).Office
                : null;
            BillingArrangement arrangement;
            if (members.Count > 1)
            {
                var presentation = group.MotherChild && matterIds.TryGetValue(legacyOf.GetValueOrDefault(mother.Key) ?? "", out var lead)
                    ? new PresentationData(InvoicePresentation.AsOneMatter, lead)
                    : new PresentationData(InvoicePresentation.EachMatter);
                if (!existing.TryGetValue(group.LegacyKey, out arrangement!))
                {
                    var motherOwn = own.GetValueOrDefault(legacyOf.GetValueOrDefault(mother.Key) ?? "");
                    var initial = shares ?? motherOwn?.Payors.Select(p => new PayorData(p.PersonId, p.AddressId, p.Share, p.PoNumber)).ToList()
                        ?? [new PayorData(client.PersonId, null, 100m)];
                    arrangement = BillingArrangement.Create(motherMatter.ClientId, (nextCode++).ToString("D4", CultureInfo.InvariantCulture),
                        new ArrangementData(GroupName(mother), feeType, currency ?? BillingArrangement.DefaultCurrency, BillingArrangement.DefaultLanguage, null, null, null,
                            FixedFee: terms.FixedFee, Presentation: presentation, Excess: terms.Excess, Minimum: terms.Minimum, Caps: terms.Caps)
                        { BillingOfficeId = billingOffice }, initial, Actor, now);
                    arrangement.SetLegacyKey(GroupSource, group.LegacyKey);
                    arrangement.MarkCapsFromPreload(terms.CapsFromPreload);
                    if (shares is not null)
                    {
                        arrangement.MarkPayorsSetByBillingPreload(); // the Payors came from the legacy billing data: Billing's from now on
                    }

                    db.Arrangements.Add(arrangement);
                    touched.Add(arrangement.Id);
                    report.CountCreated();
                }
                else if (Apply(arrangement, GroupName(mother), feeType, currency, billingOffice, presentation, shares, terms, now))
                {
                    touched.Add(arrangement.Id);
                    report.CountUpdated();
                }

                if (!arrangement.Active && arrangement.InactiveReason == UngroupedReason)
                {
                    arrangement.Activate(Actor, now); // grouped again in the legacy
                    touched.Add(arrangement.Id);
                }
            }
            else if (own.TryGetValue(legacyOf[members[0].Key], out arrangement!))
            {
                // A Caso alone: its Matter's own arrangement takes the Caso's settings (and bills again if a past run grouped it).
                if (Apply(arrangement, arrangement.Name, feeType, currency, billingOffice, null, shares, terms, now))
                {
                    touched.Add(arrangement.Id);
                }

                if (!arrangement.Active && arrangement.InactiveReason == GroupedReason)
                {
                    arrangement.Activate(Actor, now);
                    touched.Add(arrangement.Id);
                }

                report.Count("casosAlone");
            }
            else
            {
                continue; // no own arrangement: Legal's step reported the Matter
            }

            CheckOffice(arrangement, mother.Key, "ORGNCODIG", mother.BillingOffice?.ToString(CultureInfo.InvariantCulture));
            var currencyChecks = (arrangement.CurrencyCheck, arrangement.CapCurrencyCheck);
            CheckCurrencies(report, arrangement, mother.Key, _sisjuriCurrencies, settle: true,
                ("MOEDA", mother.Currency, ArrangementCurrencyField.Currency), ("MOEDALIMITEHORA", mother.CapCurrency, ArrangementCurrencyField.CapCurrency));
            if ((arrangement.CurrencyCheck, arrangement.CapCurrencyCheck) != currencyChecks)
            {
                touched.Add(arrangement.Id);
            }

            // Billing Stopped from the Caso whose settings the arrangement takes (BA §4.4), until a User changes it.
            if (arrangement.StopFromPreload(mother.Stop))
            {
                touched.Add(arrangement.Id);
                if (mother.Stop.Any)
                {
                    Add(report, "billingStopped", 1);
                }
            }

            foreach (var member in members)
            {
                arrangementOf[member.Key] = arrangement.Id;
            }
        }

        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        touched.UnionWith(await CoverAsync(batch, legacyOf, matterIds, summaries, arrangementOf, byKey, groupOf, report, ct));
        touched.UnionWith(await DeactivateEmptiedAsync(groups.Where(g => g.Members.Count > 1).SelectMany(g => g.Members).Select(m => legacyOf[m.Key]).Where(matterIds.ContainsKey).ToList(),
            summaries.Values.Select(m => m.ClientId).Distinct().ToList(), ct));
        foreach (var ids in touched.Chunk(500))
        {
            await db.RefreshStatusAsync(db.Arrangements.Where(a => ids.Contains(a.Id)), Months.Start(clock.Today), force: true, ct);
        }

        // Data Issues on the Matters: a group's findings on each of its members; a member's own on itself.
        string[] memberCodes = [MatterPayorIssues.MemberDiffers, MatterPayorIssues.MatterDiscountInvalid, MatterPayorIssues.GroupMemberOwnPayors, MatterPayorIssues.GroupMotherNotMigrated,
            MatterPayorIssues.PayorBillingOfficeDiffers];
        var issues = new List<DataIssueInput>();
        var records = new List<Guid>();
        foreach (var group in groups)
        {
            var groupFindings = findings.GetValueOrDefault(group.Mother.Key)?.Where(f => !memberCodes.Contains(f.Code)).ToList() ?? [];
            foreach (var member in group.Members)
            {
                if (!matterIds.TryGetValue(legacyOf[member.Key], out var matterId))
                {
                    continue;
                }

                handled.Add(legacyOf[member.Key]);
                records.Add(matterId);
                var memberFindings = findings.GetValueOrDefault(member.Key)?.Where(f => memberCodes.Contains(f.Code)) ?? [];
                issues.AddRange(groupFindings.Concat(memberFindings).Select(f => new DataIssueInput(MatterEntity, matterId, f.Code, legacyOf[member.Key], f.Value)));
            }
        }

        ReportFindings(report, findings);
        await dataIssues.SyncMigrationIssuesAsync(MatterEntity, records, issues.DistinctBy(i => (i.RecordId, i.Code)).ToList(), ct, GroupOwns);
        db.ChangeTracker.Clear();
        context.Progress($"{GroupEntity}: {report.Read} read");
    }

    /// <summary>
    /// Applies the Caso's settings and Payors to an existing arrangement only when something differs (a re-run over 300,000 arrangements
    /// writes nothing). Payors are left as they are when <paramref name="payors"/> is null or a User changed them; a Payor that stays keeps
    /// its address, PO number and overrides.
    /// </summary>
    private static bool Apply(BillingArrangement arrangement, string name, Guid? feeType, string? currency, Guid? billingOffice, PresentationData? presentation,
        List<PayorData>? payors, MethodTermsSet terms, DateTimeOffset now)
    {
        // A later run whose legacy Payors give nothing (none brought over, or a Person twice) hands the Payors back to Legal's step,
        // which restores the Matter's single legacy Payor from the next run; Payors a User changed stay the User's.
        var released = payors is null && !arrangement.PayorsChangedByUser && arrangement.PayorsSetByBillingPreload;
        if (released)
        {
            arrangement.ReleasePayorsSetByBillingPreload();
        }

        if (arrangement.PayorsChangedByUser)
        {
            payors = null;
        }

        if (payors is not null)
        {
            // A Payor that stays keeps its address, PO number and overrides; only its billing office follows the legacy (its own, or none).
            var current = arrangement.Payors.ToDictionary(p => p.PersonId);
            payors = [.. payors.Select(p => current.TryGetValue(p.PersonId, out var row)
                ? p with
                {
                    AddressId = row.AddressId,
                    PoNumber = row.PoNumber,
                    Overrides = new PayorOverrides(row.CurrencyOverride, row.InvoiceLanguageOverride, row.CoverLetterLanguageOverride, row.DiscountOverride,
                        row.PaymentTermsOverride, p.Overrides?.BillingOfficeId),
                }
                : p)];
        }

        var data = new ArrangementData(name, feeType ?? arrangement.FeeTypeId, currency ?? arrangement.Currency, arrangement.InvoiceLanguage, arrangement.CoverLetterLanguage,
            arrangement.Narrative, arrangement.Notes, FixedFee: terms.FixedFee, Presentation: presentation, Excess: terms.Excess, Minimum: terms.Minimum, Caps: terms.Caps)
        { BillingOfficeId = billingOffice };
        // Compared as sets (Person and share, sorted): the database returns owned rows in no particular order.
        var samePayors = payors is null || (payors.Select(p => (p.PersonId, p.Share, p.Overrides?.BillingOfficeId)).Order()
                .SequenceEqual(arrangement.Payors.Select(p => (p.PersonId, p.Share, p.BillingOfficeOverrideId)).Order())
            && payors.All(p => p.Contacts is null || arrangement.Payors.First(a => a.PersonId == p.PersonId).Contacts.Select(c => c.PersonId).Order().SequenceEqual(p.Contacts.Select(c => c.PersonId).Order())));
        var same = BillingArrangement.Normalize(name) == arrangement.Name && data.FeeTypeId == arrangement.FeeTypeId && data.Currency == arrangement.Currency
            && (billingOffice is null || billingOffice == arrangement.BillingOfficeId)
            && (presentation is null || (presentation.Mode == arrangement.Presentation && presentation.PresentedAsMatterId == arrangement.PresentedAsMatterId))
            && terms.Excess == arrangement.Excess && terms.Minimum == arrangement.Minimum && terms.Caps == arrangement.Caps
            && (terms.FixedFee is null || terms.FixedFee == arrangement.FixedFee)
            && terms.CapsFromPreload == arrangement.CapsFromPreload;
        // From now on the Payors are Billing's to keep (Legal's step stops restoring the Matter's legacy Payor): set once, first run only.
        var owned = payors is not null && !arrangement.PayorsSetByBillingPreload;
        if (owned)
        {
            arrangement.MarkPayorsSetByBillingPreload();
        }

        if (same && samePayors)
        {
            return owned || released;
        }

        arrangement.Update(data, samePayors ? null : payors, Actor, now);
        arrangement.MarkCapsFromPreload(terms.CapsFromPreload);
        return true;
    }

    /// <summary>
    /// Moves each Matter's coverage to the arrangement that bills each kind (fees and success fees: its group's; services and expenses:
    /// the group of the Caso PASTABELADO / PASTADESPESA point at, else the fees one), removes the kinds SISJURI doesn't bill, adds back a
    /// kind it bills again (from the fees row's first month), and sets the Matter discounts. Set statements per target and kind; returns
    /// the arrangements whose coverage changed.
    /// </summary>
    private async Task<HashSet<Guid>> CoverAsync(
        List<Caso> batch, Dictionary<string, string> legacyOf, IReadOnlyDictionary<string, Guid> matterIds, IReadOnlyDictionary<Guid, MatterSummary> summaries,
        Dictionary<string, Guid> arrangementOf, Dictionary<string, Caso> byKey, Dictionary<string, Group> groupOf, EntityReport report, CancellationToken ct)
    {
        var mapped = batch.Where(c => arrangementOf.ContainsKey(c.Key)).ToList();
        var matterOf = mapped.ToDictionary(c => c.Key, c => matterIds[legacyOf[c.Key]], StringComparer.Ordinal);
        var rows = new List<(Guid MatterId, ItemKind Kind, Guid ArrangementId, DateOnly From, decimal? Discount)>();
        foreach (var chunk in matterOf.Values.Chunk(1000))
        {
            var ids = chunk.ToList();
            rows.AddRange((await db.Coverage.AsNoTracking().Where(c => ids.Contains(c.MatterId))
                .Select(c => new { c.MatterId, c.ItemKind, c.ArrangementId, c.FromMonth, c.MatterDiscountPercent }).ToListAsync(ct))
                .Select(r => (r.MatterId, r.ItemKind, r.ArrangementId, r.FromMonth, r.MatterDiscountPercent)));
        }

        var byMatter = rows.ToLookup(r => r.MatterId);
        Guid Pointed(Caso caso, string? pointer)
        {
            if (pointer is null)
            {
                return arrangementOf[caso.Key];
            }

            var target = CasoKey(caso.Client, pointer);
            if (groupOf.TryGetValue(target, out var group)
                && group.Members.Select(m => arrangementOf.TryGetValue(m.Key, out var a) ? a : (Guid?)null).FirstOrDefault(a => a is not null) is { } id)
            {
                return id;
            }

            report.Count(byKey.ContainsKey(target) ? "groupingTargetsWithoutArrangement" : "groupingTargetsMissing");
            return arrangementOf[caso.Key];
        }

        var moves = new Dictionary<(Guid Target, ItemKind Kind), List<Guid>>();
        var removals = new Dictionary<ItemKind, List<Guid>>();
        var adds = new List<BillingCoverage>();
        var discounts = new Dictionary<decimal, List<Guid>>();
        var cleared = new List<Guid>();
        var touched = new HashSet<Guid>();
        var now = clock.Now;
        foreach (var caso in mapped)
        {
            var matterId = matterOf[caso.Key];
            var current = byMatter[matterId].ToList();
            var fees = arrangementOf[caso.Key];
            var targets = new Dictionary<ItemKind, Guid?>
            {
                [ItemKind.Fees] = fees,
                [ItemKind.SuccessFees] = fees,
                [ItemKind.Services] = caso.ServicesNotBilled ? null : Pointed(caso, caso.ServicesCaso),
                [ItemKind.Expenses] = caso.ExpensesNotBilled ? null : Pointed(caso, caso.ExpensesCaso),
            };
            var from = current.Where(r => r.Kind == ItemKind.Fees).Select(r => (DateOnly?)r.From).Min()
                ?? (summaries.TryGetValue(matterId, out var m) && m.OpenedOn != default ? Months.Start(m.OpenedOn) : Months.Start(clock.Today));
            foreach (var (kind, target) in targets)
            {
                var held = current.Where(r => r.Kind == kind).ToList();
                if (target is not { } to)
                {
                    if (held.Count > 0)
                    {
                        (removals.TryGetValue(kind, out var list) ? list : removals[kind] = []).Add(matterId);
                        touched.UnionWith(held.Select(h => h.ArrangementId));
                    }
                }
                else if (held.Count == 0)
                {
                    adds.Add(BillingCoverage.Create(to, matterId, kind, from, null, Actor, now));
                    touched.Add(to);
                }
                else if (held.Any(h => h.ArrangementId != to))
                {
                    (moves.TryGetValue((to, kind), out var list) ? list : moves[(to, kind)] = []).Add(matterId);
                    touched.Add(to);
                    touched.UnionWith(held.Select(h => h.ArrangementId));
                }
            }

            var discount = caso.Discount is { } d && d != 0m && d >= -99.99m && d <= 100m ? Math.Round(d, 2, MidpointRounding.AwayFromZero) : (decimal?)null;
            if (current.Where(r => r.Kind == ItemKind.Fees).Any(r => r.Discount != discount) || (discount is not null && !current.Any(r => r.Kind == ItemKind.Fees)))
            {
                if (discount is { } value)
                {
                    (discounts.TryGetValue(value, out var list) ? list : discounts[value] = []).Add(matterId);
                }
                else
                {
                    cleared.Add(matterId);
                }
            }
        }

        if (moves.Count == 0 && removals.Count == 0 && adds.Count == 0 && discounts.Count == 0 && cleared.Count == 0)
        {
            return touched;
        }

        // The Pre-load runs before the Cutover, when no User edits coverage; a re-run finds the rows where they are.
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            foreach (var ((target, kind), list) in moves)
            {
                foreach (var chunk in list.Chunk(1000))
                {
                    var ids = chunk.ToList();
                    await db.Coverage.Where(c => ids.Contains(c.MatterId) && c.ItemKind == kind && c.ArrangementId != target)
                        .ExecuteUpdateAsync(u => u.SetProperty(c => c.ArrangementId, target), ct);
                }
            }

            foreach (var (kind, list) in removals)
            {
                foreach (var chunk in list.Chunk(1000))
                {
                    var ids = chunk.ToList();
                    await db.Coverage.Where(c => ids.Contains(c.MatterId) && c.ItemKind == kind).ExecuteDeleteAsync(ct);
                }
            }

            db.Coverage.AddRange(adds);
            await db.SaveChangesAsync(ct);
            foreach (var (value, list) in discounts.Select(d => ((decimal?)d.Key, d.Value)).Append((null, cleared)))
            {
                foreach (var chunk in list.Chunk(1000))
                {
                    var ids = chunk.ToList();
                    await db.Coverage.Where(c => ids.Contains(c.MatterId) && c.ItemKind == ItemKind.Fees)
                        .ExecuteUpdateAsync(u => u.SetProperty(c => c.MatterDiscountPercent, value), ct);
                }
            }

            await transaction.CommitAsync(ct);
        }

        db.ChangeTracker.Clear();
        Add(report, "coverageMoved", moves.Values.Sum(l => l.Count));
        Add(report, "coverageRemoved", removals.Values.Sum(l => l.Count));
        Add(report, "coverageAdded", adds.Count);
        return touched;
    }

    /// <summary>
    /// Arrangements left with no coverage are deactivated (they would bill nothing): the own arrangements of grouped Matters, and the
    /// page's group arrangements whose group SISJURI undid. Either is reactivated when a later run gives it Matters again.
    /// </summary>
    private async Task<HashSet<Guid>> DeactivateEmptiedAsync(List<string> grouped, List<Guid> clientIds, CancellationToken ct)
    {
        var changed = new HashSet<Guid>();
        foreach (var chunk in grouped.Chunk(500))
        {
            var keys = chunk.ToList();
            foreach (var arrangement in await db.Arrangements.Where(a => a.LegacySource == LegalLegacySources.Matter && keys.Contains(a.LegacyId!) && a.Active && !a.Coverage.Any()).ToListAsync(ct))
            {
                arrangement.Deactivate(GroupedReason, Actor, clock.Now);
                changed.Add(arrangement.Id);
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }

        foreach (var chunk in clientIds.Chunk(500))
        {
            var ids = chunk.ToList();
            foreach (var arrangement in await db.Arrangements.Where(a => a.LegacySource == GroupSource && ids.Contains(a.ClientId) && a.Active && !a.Coverage.Any()).ToListAsync(ct))
            {
                arrangement.Deactivate(UngroupedReason, Actor, clock.Now);
                changed.Add(arrangement.Id);
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }

        return changed;
    }

    private static void Add(EntityReport report, string total, long count) => report.Totals.AddOrUpdate(total, count, (_, n) => n + count);

    private static void ReportFindings(EntityReport report, Dictionary<string, List<(string Code, string? Value)>> findings)
    {
        foreach (var (caso, list) in findings)
        {
            foreach (var code in list.Select(f => f.Code).Distinct(StringComparer.Ordinal))
            {
                report.Issue(code, caso);
            }
        }
    }

    /// <summary>
    /// Shares in cents. When the legacy shares add up to 100, the cents lost to rounding go to the largest share (the first on ties), so
    /// they still do; otherwise they are kept as rounded (the mother's <c>payor-shares-not-100</c> says so). A share that rounds to zero
    /// or less is left out (it bills nothing; the sum shows it). Null when none is left.
    /// </summary>
    private static List<PayorData>? CentShares(List<(Guid Person, decimal Share, Guid? Office)> known)
    {
        var sum = known.Sum(k => k.Share);
        var rounded = known.Select(k => Math.Round(k.Share, 2, MidpointRounding.AwayFromZero)).ToArray();
        if (Math.Abs(sum - 100m) < 0.00001m)
        {
            var largest = Array.IndexOf(rounded, rounded.Max());
            rounded[largest] += 100m - rounded.Sum();
        }

        var payors = known.Select((k, i) => new PayorData(k.Person, null, rounded[i], Overrides: k.Office is { } office ? new PayorOverrides(BillingOfficeId: office) : null))
            .Where(p => p.Share > 0m).ToList();
        return payors.Count > 0 ? payors : null;
    }

    /// <summary>The method the <c>TPCOB*</c> flags name (research §4.1, the LegalDesk 12 sync's names), as the seeded Fee Type's code.</summary>
    private static string? FeeTypeFor(Caso c) => (c.Hourly, c.Fixed) switch
    {
        _ when c.NoCharge => "NCOBRAR",
        (true, true) => c.ExcessType is not null && c.ExcessWithFixed ? "MINIMO" : "MISTO",
        (false, true) => "FIXO",
        // An overall cap: HORA-LG (with or without VALORLIMITEFAT, both caps apply); VALORLIMITEFAT alone: HORA-LF (billing-methods-m3.md §8 step 5).
        (true, false) => c.HourCap is > 0m ? "HORA-LG" : c.InvoiceCap is > 0m ? "HORA-LF" : "HORA",
        _ => null,
    };

    /// <summary>
    /// The Misto, Valor mínimo and cap terms of a Caso (billing-methods-m3.md §6), each empty when its method doesn't use it (so a
    /// re-run after a Fee Type change clears them). Contract children inherit the mother's (ATU:4205-4225): only the mother is read.
    /// <list type="bullet">
    /// <item>Misto: the Excess Period is <c>PERCOBEXCEDENTE</c>; <c>TIPOCOBEXCE = 'H'</c> allows <c>LIMHORADESC</c> hours, otherwise the
    /// allowance is <c>nvl(VALORATUALIZADO, VALORBASE)</c>. <c>LIMHORADESC</c> null: SISJURI skips the excess logic (OBJ:12720) and bills the
    /// hours in full, so the allowance is 0.</item>
    /// <item>Valor mínimo: <c>'V'</c> discounts <c>LIMHORADESC</c>% off the minimum (0: plain), <c>'H'</c> allows <c>LIMHORADESC</c> hours;
    /// <c>LIMHORADESC</c> null leaves no variant (incomplete until someone chooses; never a plain minimum, §3.3).</item>
    /// <item>Caps: <c>VALORLIMITEHORA</c> and <c>VALORLIMITEFAT</c> above zero, in <c>MOEDALIMITEHORA</c>; <c>SALDOINICIALHORA</c> is the
    /// opening consumed (SISJURI's invoiced consumption is added by the cap slice's pass).</item>
    /// </list>
    /// </summary>
    private static MethodTermsSet MethodTermsFor(Caso c, string? feeTypeCode)
    {
        var excess = new ExcessTerms();
        var minimum = new MinimumTerms();
        var caps = new CapTerms();
        string? invalid = null;
        switch (feeTypeCode)
        {
            // LIMHORADESC out of range (hours below zero, a percentage outside 0-100) is never read as something else: the terms stay
            // incomplete and the Matter gets the Data Issue method-terms-invalid with the legacy value.
            case "MISTO":
                if (c.ExcessType == "H" && c.HourLimit is < 0m)
                {
                    invalid = $"LIMHORADESC={c.HourLimit.Value.ToString(CultureInfo.InvariantCulture)}";
                    excess = new ExcessTerms { FrequencyMonths = Frequency(c.ExcessMonths), AllowanceKind = AllowanceKind.Hours };
                }
                else
                {
                    excess = c.ExcessType == "H" && c.HourLimit is { } hours
                        ? new ExcessTerms { FrequencyMonths = Frequency(c.ExcessMonths), AllowanceKind = AllowanceKind.Hours, AllowanceHours = Round(hours) }
                        : new ExcessTerms { FrequencyMonths = Frequency(c.ExcessMonths), AllowanceKind = AllowanceKind.Value, AllowanceValue = c.HourLimit is null ? 0m : Round(c.UpdatedBase ?? c.Base) };
                }

                break;
            case "MINIMO":
                minimum = c.HourLimit switch
                {
                    null => new MinimumTerms(),
                    < 0m => new MinimumTerms(),
                    var h when c.ExcessType == "H" => new MinimumTerms { Variant = MinimumVariant.HourAllowance, AllowanceHours = Round(h) },
                    > 100m => new MinimumTerms(),
                    var p when p is > 0m => new MinimumTerms { Variant = MinimumVariant.MinimumDiscount, DiscountPercent = Round(p) },
                    _ => new MinimumTerms { Variant = MinimumVariant.Plain }, // 0%: the greater of hours and minimum
                };
                if (c.HourLimit is < 0m || (c.ExcessType != "H" && c.HourLimit is > 100m))
                {
                    invalid = $"LIMHORADESC={c.HourLimit!.Value.ToString(CultureInfo.InvariantCulture)}";
                }

                break;
        }

        // Caps on the capped hourly Fee Types: HORA-LG (overall, and a per-invoice cap too when set) and HORA-LF (per-invoice only).
        if (feeTypeCode is "HORA-LG" or "HORA-LF" && (c.HourCap is > 0m || c.InvoiceCap is > 0m))
        {
            caps = new CapTerms
            {
                Currency = c.CapCurrency, // already an ISO code, or null (the arrangement's)
                OverallAmount = c.HourCap is > 0m ? Round(c.HourCap) : null,
                OpeningConsumed = c.HourCap is > 0m ? Math.Max(decimal.Round(c.CapOpening ?? 0m, 2), 0m) : null,
                InvoiceAmount = c.InvoiceCap is > 0m ? Round(c.InvoiceCap) : null,
            };
        }

        return new(excess, minimum, caps, invalid);

        static int? Frequency(decimal? m) => m is >= 1m and <= 120m ? (int)m.Value : null;
        static decimal? Round(decimal? v) => v is { } d ? decimal.Round(d, 2) : null;
    }

    /// <param name="Invalid">The legacy value of an out-of-range <c>LIMHORADESC</c>, for the Data Issue.</param>
    private sealed record MethodTermsSet(ExcessTerms Excess, MinimumTerms Minimum, CapTerms Caps, string? Invalid)
    {
        /// <summary>The mother's fixed-fee terms for the fixed, mixed and minimum-value Fee Types; null keeps the arrangement's.</summary>
        public FixedFeeTerms? FixedFee { get; init; }

        /// <summary>The overall cap came from SISJURI: its consumption there is still to be brought over by the cap slice.</summary>
        public bool CapsFromPreload => Caps.OverallAmount is not null;
    }

    /// <summary>The values a member must share with its mother (spec §8): currency, languages and, in a contract group, Payors.</summary>
    private static Dictionary<string, string> Signature(Caso c, string? payors)
    {
        var signature = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["MOEDA"] = c.Currency ?? "",
            ["IDIOMA"] = c.Language ?? "",
            ["IDIOMA_CARTA_COB"] = c.LetterLanguage ?? "",
            ["ENC_HONOR"] = c.FeesStopped ? "S" : "N",
            ["ENC_DESP"] = c.ExpensesStopped ? "S" : "N",
            ["ORGNCODIG"] = c.BillingOffice?.ToString(CultureInfo.InvariantCulture) ?? "",
        };
        if (payors is not null)
        {
            signature["PAGADORES"] = payors;
        }

        return signature;
    }

    private static string GroupName(Caso mother)
    {
        var name = BillingArrangement.Normalize(mother.Title ?? "");
        name = string.IsNullOrEmpty(name) ? $"Caso {mother.ClientText}/{mother.PastaText}" : name;
        return name[..Math.Min(name.Length, BillingArrangement.NameMaxLength)];
    }

    /// <summary>A SISJURI code as a key (<see cref="LegacyCodes.Code"/>: <c>PASTA</c> is a number; LegalDesk 12 may pad the code).</summary>
    private static string Code(string text) => LegacyCodes.Code(text);

    private static string CasoKey(string client, string pasta) => LegacyCodes.CasoKey(client, pasta);

    /// <summary>An address of the Client as the SISJURI sync codes its LegalDesk 12 Payor (<c>CAD_CLIENTEPAGADOR.CODIGO</c>).</summary>
    private static string AddressRef(string client, string address) => $"{client.Trim()}/{address.Trim()}";

    private static string InList(IEnumerable<string> values) => string.Join(", ", values.Select(v => $"'{v.Replace("'", "''", StringComparison.Ordinal)}'"));

    /// <param name="MotherChild">A mother/child group (PASTAMAEFILHO) of two or more: presented as one Matter under the mother.</param>
    private sealed record Group(string Client, string Key, Caso Mother, List<Caso> Members, bool MotherChild)
    {
        public string LegacyKey => $"{Client}/{Key}";
    }

    /// <summary>One <c>RCR.PASTA</c> row, with the columns this step reads.</summary>
    private sealed record Caso(
        string ClientText, string PastaText, string? MotherOf, string? ContractOf, string? ServicesCaso, string? ExpensesCaso, bool ServicesNotBilled,
        bool ExpensesNotBilled, decimal? Discount, string? Address, string? Currency, string? Language, string? LetterLanguage, string? Title, bool Hourly,
        bool Fixed, bool NoCharge, string? ExcessType, bool ExcessWithFixed, decimal? HourCap, decimal? ExcessMonths = null, decimal? HourLimit = null,
        decimal? Base = null, decimal? UpdatedBase = null, string? CapCurrency = null, decimal? CapOpening = null, decimal? InvoiceCap = null,
        bool FeesStopped = false, bool ExpensesStopped = false)
    {
        /// <summary>The fixed-fee terms (<c>CasoCondicoesTipoFatFA.dfm</c>): currency, billing periodicity, reference period, first due date, base date.</summary>
        public string? FixedCurrency { get; init; }
        public decimal? FixedMonths { get; init; }
        public DateOnly? ReferenceStart { get; init; }
        public DateOnly? ReferenceEnd { get; init; }
        public DateOnly? FirstDue { get; init; }
        public DateOnly? BaseDate { get; init; }

        /// <summary>The correction: <c>TIPOCORRECAO</c> (N/I/T), <c>INDICECONV</c>, <c>TABELACONV</c>, <c>PERCORRECAO</c> (months), and <c>DATAATUALIZACAO</c>.</summary>
        public string? CorrectionType { get; init; }
        public string? CorrectionIndex { get; init; }
        public string? CorrectionTable { get; init; }
        public decimal? CorrectionMonths { get; init; }
        public DateOnly? UpdatedOn { get; init; }
        public bool OpenEnded { get; init; }
        public bool AtMatterEnd { get; init; }
        public string? FixedDescription { get; init; }

        /// <summary>
        /// "Escritório que será faturado" (<c>ORGNCODIG</c>): the office SISJURI's pré-fatura takes from the billing Caso and numbers the
        /// invoice in (spec §8). Not <c>ESCRITORIO</c>, the Caso's own office, which became the Matter's Office. Null on a provisional Caso.
        /// </summary>
        public long? BillingOffice { get; init; }

        /// <summary>
        /// Billing Stopped as SISJURI flags it (BA §4.4): <c>ENC_HONOR</c> stops fees; <c>ENC_DESP</c> stops expenses and flat-fee services, as
        /// SISJURI's own sync maps it to LegalDesk 12 (<c>CContratos_SSJR</c>, S05:35028-35087). Success fees have no flag.
        /// </summary>
        public BillingStop Stop => new(FeesStopped ? StoppedReason : null, ExpensesStopped ? StoppedReason : null, ExpensesStopped ? StoppedReason : null);

        public string Client { get; } = Code(ClientText);
        public string Key { get; } = CasoKey(ClientText, PastaText);

        /// <summary><c>decode(PASTAMAEFILHO, -1, decode(CONTRATO, -1, PASTA, CONTRATO), PASTAMAEFILHO)</c>, as a code.</summary>
        public string Group => MotherOf ?? ContractOf ?? Code(PastaText);

        public bool MotherChild => MotherOf is not null;

        public static Caso Read(IReadOnlyDictionary<string, object?> values)
        {
            string? Pointer(string column) => Text(values, column) is { } t && t.Trim() != "-1" ? Code(t) : null;
            decimal? Number(string column) => values.GetValueOrDefault(column) is { } v and not DBNull ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : null;
            return new(Text(values, "COD_CLIENTE")!, Text(values, "PASTA")!, Pointer("PASTAMAEFILHO"), Pointer("CONTRATO"), Pointer("PASTABELADO"), Pointer("PASTADESPESA"),
                Text(values, "COBRARTABELADO") == "2", Text(values, "DESPESAS") == "3", Number("DESCPADRAO"), Text(values, "COD_ENDERECO"), Text(values, "MOEDA"),
                Text(values, "IDIOMA"), Text(values, "IDIOMA_CARTA_COB"), Text(values, "TITULO"), Text(values, "TPCOBHORA") == "S", Text(values, "TPCOBFIXO") == "S",
                Text(values, "TPCOBNCOBRAR") == "S", Text(values, "TIPOCOBEXCE"), Text(values, "EXCEDENTEFIXO") == "S", Number("VALORLIMITEHORA"),
                Number("PERCOBEXCEDENTE"), Number("LIMHORADESC"), Number("VALORBASE"), Number("VALORATUALIZADO"), Text(values, "MOEDALIMITEHORA")?.Trim().ToUpperInvariant(),
                Number("SALDOINICIALHORA"), Number("VALORLIMITEFAT"), Text(values, "ENC_HONOR")?.Trim() == "S", Text(values, "ENC_DESP")?.Trim() == "S")
            {
                FixedCurrency = Text(values, "MOEDACOND")?.Trim(),
                FixedMonths = Number("PERCOBFIXO"),
                ReferenceStart = Day("DATAREFINI"),
                ReferenceEnd = Day("DATAREFFIM"),
                FirstDue = Day("DATA_VENC"),
                BaseDate = Day("DATA_BASE"),
                UpdatedOn = Day("DATAATUALIZACAO"),
                CorrectionType = Text(values, "TIPOCORRECAO"),
                CorrectionIndex = Text(values, "INDICECONV"),
                CorrectionTable = Text(values, "TABELACONV"),
                CorrectionMonths = Number("PERCORRECAO"),
                OpenEnded = Text(values, "PARCELAFIXA")?.Trim() == "S",
                AtMatterEnd = Text(values, "FINALCASO")?.Trim() == "S",
                FixedDescription = Text(values, "DESCRICAORELAT"),
                BillingOffice = Number("ORGNCODIG") is { } office ? (long)office : null,
            };

            DateOnly? Day(string column) => Text(values, column) is { } t ? DateOnly.ParseExact(t.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
        }
    }
}
