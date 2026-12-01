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
/// <item>Settings from the mother: Fee Type from the <c>TPCOB*</c> flags, currency (<c>MOEDA</c>), Payors (<c>SSJR.CAD_MULTIPAYER_PASTA</c>,
/// else <c>COD_ENDERECO</c> at 100%; shares in cents as for LegalDesk 12's rules) and invoice copies (<c>RCR.COPIAFATURA</c>) as
/// non-primary Invoice Contacts of the first Payor. A member whose currency, languages or Payors differ gets
/// <c>arrangement-member-differs</c>.</item>
/// <item>Services and expenses go to the arrangement of the Caso <c>PASTABELADO</c> / <c>PASTADESPESA</c> point at (−1: the fees
/// arrangement), and are not covered when <c>COBRARTABELADO = 2</c> / <c>DESPESAS = 3</c>. Each Caso's <c>DESCPADRAO</c> is its Matter discount.</item>
/// <item>A Matter an active LegalDesk 12 BackOffice rule bills stays with that rule (decided 2026-12-01).</item>
/// </list>
/// Read as one stream ordered by Client and cut into batches of whole Clients (groups never cross Clients); a few queries and one
/// save per batch, coverage moved by set statements. Reports carry codes and legacy keys only (ADR-0025).
/// </summary>
internal sealed partial class BillingArrangementsPreload
{
    public const string GroupSource = "ssjr.pasta";
    private const string GroupEntity = "billing-group";
    private const string GroupedReason = "Caso faturado pelo agrupamento do SISJURI";
    private const string UngroupedReason = "Agrupamento desfeito no SISJURI";

    /// <summary>Casos per batch, rounded up to whole Clients (500; a test lowers it to cross batches).</summary>
    internal static int CasosPerBatch { get; set; } = 500;

    private static readonly IReadOnlyList<string> SisjuriColumns =
    [
        .. Columns("RCR.PASTA", "COD_CLIENTE", "PASTA", "PASTAMAEFILHO", "CONTRATO", "PASTABELADO", "PASTADESPESA", "COBRARTABELADO", "DESPESAS", "DESCPADRAO",
            "COD_ENDERECO", "MOEDA", "IDIOMA", "IDIOMA_CARTA_COB", "TITULO", "TPCOBHORA", "TPCOBFIXO", "TPCOBNCOBRAR", "TIPOCOBEXCE", "EXCEDENTEFIXO",
            "VALORLIMITEHORA"),
        .. Columns("SSJR.CAD_MULTIPAYER_PASTA", "COD_CLIENTE", "PASTA", "COD_ENDERECO", "PERCENTUAL"),
        .. Columns("RCR.COPIAFATURA", "CFANCODCLIENTE", "CFANCODPASTA", "CFANCODENDERECO"),
    ];

    /// <summary>The Matter codes this part raises and syncs on the Matters it takes.</summary>
    private static bool GroupOwns(string code) => code is not (CoverageConflict or ArrangementCreated) && MatterPayorIssues.RaisedByBillingPreload.Contains(code);

    /// <summary>Maps SISJURI's groups; returns the legacy ids of the Matters it took (their Payor issues are its own).</summary>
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
        var feeTypes = context.DryRun ? [] : await db.FeeTypes.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id, StringComparer.OrdinalIgnoreCase, ct);
        var batch = new List<Caso>();
        await foreach (var values in context.Source.QueryAsync("""
            SELECT p.cod_cliente, p.pasta, p.pastamaefilho, p.contrato, p.pastabelado, p.pastadespesa, p.cobrartabelado, p.despesas, p.descpadrao,
                   p.cod_endereco, p.moeda, p.idioma, p.idioma_carta_cob, p.titulo, p.tpcobhora, p.tpcobfixo, p.tpcobncobrar, p.tipocobexce,
                   p.excedentefixo, p.valorlimitehora
            FROM rcr.pasta p
            ORDER BY p.cod_cliente, p.pasta
            """, ct))
        {
            report.CountRead();
            var caso = Caso.Read(values);
            if (batch.Count >= CasosPerBatch && batch[^1].Client != caso.Client)
            {
                await GroupBatchAsync(context, s, report, batch, present, ruleMatters, feeTypes, handled, ct);
                batch.Clear();
            }

            batch.Add(caso);
        }

        await GroupBatchAsync(context, s, report, batch, present, ruleMatters, feeTypes, handled, ct);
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

    /// <summary>One batch of whole Clients: their groups, arrangements, coverage, discounts and Data Issues.</summary>
    private async Task GroupBatchAsync(
        PreloadContext context, string s, EntityReport report, List<Caso> batch, HashSet<string> present, IReadOnlySet<string> ruleMatters,
        Dictionary<string, Guid> feeTypes, HashSet<string> handled, CancellationToken ct)
    {
        if (batch.Count == 0)
        {
            return;
        }

        var clientTexts = batch.Select(c => c.ClientText).Distinct(StringComparer.Ordinal).ToList();

        // The LegalDesk 12 Matter of each Caso, by (client, code) as its sync filed it; a code twice is ambiguous and left alone.
        var legacyMatters = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var chunk in clientTexts.Chunk(1000))
        {
            await foreach (var values in context.Source.QueryAsync($"SELECT c.id_caso, c.cod_cliente, c.codigo FROM {s}.cad_caso c WHERE c.cod_cliente IN ({InList(chunk)})", ct))
            {
                var key = CasoKey(Text(values, "COD_CLIENTE")!, Text(values, "CODIGO")!);
                (legacyMatters.TryGetValue(key, out var list) ? list : legacyMatters[key] = []).Add(Text(values, "ID_CASO")!);
            }
        }

        var byKey = batch.ToDictionary(c => c.Key, StringComparer.Ordinal);
        var legacyOf = new Dictionary<string, string>(StringComparer.Ordinal); // Caso key → LegalDesk 12 id_caso
        foreach (var caso in batch)
        {
            if (!legacyMatters.TryGetValue(caso.Key, out var ids))
            {
                report.Count("casosWithoutMatter");
            }
            else if (ids.Count > 1)
            {
                report.Count("casosWithAmbiguousMatter");
            }
            else if (ruleMatters.Contains(ids[0]))
            {
                report.Count("casosInLegacyRules"); // an active LegalDesk 12 BackOffice rule bills it
            }
            else
            {
                legacyOf[caso.Key] = ids[0];
            }
        }

        // Payor rows and invoice copies of the batch's Casos.
        var payorRows = new Dictionary<string, List<(string Address, decimal Share)>>(StringComparer.Ordinal);
        if (present.Contains("SSJR.CAD_MULTIPAYER_PASTA"))
        {
            foreach (var chunk in clientTexts.Chunk(1000))
            {
                await foreach (var values in context.Source.QueryAsync(
                    $"SELECT m.cod_cliente, m.pasta, m.cod_endereco, m.percentual FROM ssjr.cad_multipayer_pasta m WHERE m.cod_cliente IN ({InList(chunk)}) ORDER BY m.cod_cliente, m.pasta, m.cod_endereco", ct))
                {
                    var key = CasoKey(Text(values, "COD_CLIENTE")!, Text(values, "PASTA")!);
                    var share = values.GetValueOrDefault("PERCENTUAL") is { } v and not DBNull ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : 0m;
                    (payorRows.TryGetValue(key, out var list) ? list : payorRows[key] = []).Add((AddressRef(Text(values, "COD_CLIENTE")!, Text(values, "COD_ENDERECO")!), share));
                }
            }
        }

        var copies = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (present.Contains("RCR.COPIAFATURA"))
        {
            foreach (var chunk in clientTexts.Chunk(1000))
            {
                await foreach (var values in context.Source.QueryAsync(
                    $"SELECT f.cfancodcliente, f.cfancodpasta, f.cfancodendereco FROM rcr.copiafatura f WHERE f.cfancodcliente IN ({InList(chunk)}) ORDER BY f.cfancodcliente, f.cfancodpasta, f.cfacdescricao", ct))
                {
                    var key = CasoKey(Text(values, "CFANCODCLIENTE")!, Text(values, "CFANCODPASTA")!);
                    (copies.TryGetValue(key, out var list) ? list : copies[key] = []).Add(AddressRef(Text(values, "CFANCODCLIENTE")!, Text(values, "CFANCODENDERECO")!));
                }
            }
        }

        // Each Caso's Payors as the legacy keeps them: the multipayer rows, else its main address at 100%.
        List<(string Address, decimal Share)> LegacyPayors(Caso c) =>
            payorRows.TryGetValue(c.Key, out var rows) && rows.Count > 0 ? rows : c.Address is { } a ? [(AddressRef(c.ClientText, a), 100m)] : [];

        // Groups of Casos with a Matter, in Caso order; the mother is the Caso the key names (else the first member).
        var groups = batch.Where(c => legacyOf.ContainsKey(c.Key)).GroupBy(c => (c.Client, c.Group))
            .Select(g => new Group(g.Key.Client, g.Key.Group, byKey.GetValueOrDefault(CasoKey(g.Key.Client, g.Key.Group)) ?? g.First(), [.. g]))
            .ToList();
        var groupOf = groups.SelectMany(g => g.Members.Select(m => (m.Key, g))).ToDictionary(x => x.Key, x => x.g, StringComparer.Ordinal);
        Add(report, "groups", groups.Count(g => g.Members.Count > 1));

        // A member whose currency, languages or Payors differ from the mother's (spec §8, example 16).
        var findings = new Dictionary<string, List<(string Code, string? Value)>>(StringComparer.Ordinal); // Caso key → findings
        void Find(string caso, string code, string? value) => (findings.TryGetValue(caso, out var list) ? list : findings[caso] = []).Add((code, value));
        foreach (var group in groups.Where(g => g.Members.Count > 1))
        {
            var mother = Signature(group.Mother, LegacyPayors(group.Mother));
            foreach (var member in group.Members.Where(m => m != group.Mother))
            {
                var mine = Signature(member, LegacyPayors(member));
                var differs = mine.Where(kv => mother.GetValueOrDefault(kv.Key) != kv.Value).Select(kv => $"{kv.Key}={kv.Value}").ToList();
                if (differs.Count > 0)
                {
                    Find(member.Key, MatterPayorIssues.MemberDiffers, string.Join("; ", differs));
                }
            }
        }

        // Matter discounts (DESCPADRAO, two decimals, −99.99 to 100).
        foreach (var caso in batch.Where(c => legacyOf.ContainsKey(c.Key) && c.Discount is { } d && d != 0m && (d < -99.99m || d > 100m)))
        {
            Find(caso.Key, MatterPayorIssues.MatterDiscountInvalid, caso.Discount!.Value.ToString("0.#######", CultureInfo.InvariantCulture));
        }

        if (context.DryRun)
        {
            foreach (var group in groups)
            {
                report.Count(group.Members.Count > 1 ? "groupsToCreate" : "casosAlone");
            }

            ReportFindings(report, findings);
            return;
        }

        // The platform's side: Matters, Clients, Payor Persons and the stand-in contact Persons the SISJURI sync filed copies under.
        var matterIds = await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter, legacyOf.Values.ToList(), ct);
        var summaries = await matters.GetAsync(matterIds.Values.ToList(), ct);
        var clientPersons = await clients.GetAsync(summaries.Values.Select(m => m.ClientId).Distinct().ToList(), ct);
        var addressRefs = groups.SelectMany(g => LegacyPayors(g.Mother).Select(p => p.Address).Concat(copies.GetValueOrDefault(g.Mother.Key) ?? []))
            .Distinct(StringComparer.Ordinal).ToList();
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

        var personIds = await persons.FindByLegacyIdsAsync(LegalLegacySources.Person, payorPersons.Values.Concat(standIns.Values).Distinct(StringComparer.Ordinal).ToList(), ct);
        Guid? PersonOf(string address) => payorPersons.TryGetValue(address, out var legacy) && personIds.TryGetValue(legacy, out var id) ? id : null;
        Guid? AddresseeOf(string address) => standIns.TryGetValue(address, out var legacy) && personIds.TryGetValue(legacy, out var id) ? id : PersonOf(address);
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

            // Payors from the mother, in cents (the leftover cent to the largest share); a Person twice is kept twice, never merged.
            var legacy = LegacyPayors(mother);
            var known = new List<(Guid Person, decimal Share)>();
            foreach (var (address, share) in legacy)
            {
                if (PersonOf(address) is { } person)
                {
                    known.Add((person, share));
                }
                else
                {
                    Find(mother.Key, MatterPayorIssues.PayorNotMigrated, address);
                }
            }

            var shares = CentShares(known, client.PersonId, out var total);
            if (total is { } sum)
            {
                Find(mother.Key, MatterPayorIssues.PayorSharesNot100, sum.ToString("0.#######", CultureInfo.InvariantCulture));
            }

            var repeated = known.GroupBy(k => k.Person).Any(g => g.Count() > 1);
            if (repeated)
            {
                Find(mother.Key, MatterPayorIssues.PayorRepeated, string.Join(", ", legacy.Select(l => l.Address)));
            }

            // Invoice copies: non-primary Invoice Contacts of the first Payor (the largest share), at the addressee's main address.
            if (shares.Count > 0)
            {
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
            var currency = mother.Currency is { Length: 3 } iso && iso.All(char.IsAsciiLetterUpper) ? iso : null;
            BillingArrangement arrangement;
            if (members.Count > 1)
            {
                var presentation = group.MotherChild && matterIds.TryGetValue(legacyOf.GetValueOrDefault(mother.Key) ?? "", out var lead)
                    ? new PresentationData(InvoicePresentation.AsOneMatter, lead)
                    : new PresentationData(InvoicePresentation.EachMatter);
                if (!existing.TryGetValue(group.LegacyKey, out arrangement!))
                {
                    arrangement = BillingArrangement.Create(motherMatter.ClientId, (nextCode++).ToString("D4", CultureInfo.InvariantCulture),
                        new ArrangementData(GroupName(mother), feeType, currency ?? BillingArrangement.DefaultCurrency, BillingArrangement.DefaultLanguage, null, null, null,
                            Presentation: presentation), shares, Actor, now);
                    arrangement.SetLegacyKey(GroupSource, group.LegacyKey);
                    db.Arrangements.Add(arrangement);
                    report.CountCreated();
                }
                else
                {
                    arrangement.Update(new ArrangementData(GroupName(mother), feeType ?? arrangement.FeeTypeId, currency ?? arrangement.Currency, arrangement.InvoiceLanguage,
                        arrangement.CoverLetterLanguage, arrangement.Narrative, arrangement.Notes, Presentation: presentation),
                        arrangement.PayorsChangedByUser || repeated ? null : shares, Actor, now);
                    report.CountUpdated();
                }

                if (!arrangement.Active && arrangement.InactiveReason == UngroupedReason)
                {
                    arrangement.Activate(Actor, now); // grouped again in the legacy
                }
            }
            else if (own.TryGetValue(legacyOf[members[0].Key], out arrangement!))
            {
                // A Caso alone: its Matter's own arrangement takes the Caso's settings (and bills again if a past run grouped it).
                arrangement.Update(new ArrangementData(arrangement.Name, feeType ?? arrangement.FeeTypeId, currency ?? arrangement.Currency, arrangement.InvoiceLanguage,
                    arrangement.CoverLetterLanguage, arrangement.Narrative, arrangement.Notes), arrangement.PayorsChangedByUser || repeated ? null : shares, Actor, now);
                if (!arrangement.Active && arrangement.InactiveReason == GroupedReason)
                {
                    arrangement.Activate(Actor, now);
                }

                report.Count("casosAlone");
            }
            else
            {
                continue; // no own arrangement: Legal's step reported the Matter
            }

            foreach (var member in members)
            {
                arrangementOf[member.Key] = arrangement.Id;
            }
        }

        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var touched = await CoverAsync(batch, legacyOf, matterIds, summaries, arrangementOf, byKey, groupOf, report, ct);
        await DeactivateEmptiedAsync(groups.Where(g => g.Members.Count > 1).SelectMany(g => g.Members).Select(m => legacyOf[m.Key]).Where(matterIds.ContainsKey).ToList(),
            summaries.Values.Select(m => m.ClientId).Distinct().ToList(), ct);
        foreach (var ids in touched.Chunk(500))
        {
            await db.RefreshStatusAsync(db.Arrangements.Where(a => ids.Contains(a.Id)), Months.Start(clock.Today), force: true, ct);
        }

        // Data Issues on the Matters: a group's findings on each of its members; a member's own on itself.
        var issues = new List<DataIssueInput>();
        var records = new List<Guid>();
        foreach (var group in groups)
        {
            var groupFindings = findings.GetValueOrDefault(group.Mother.Key)?.Where(f => f.Code != MatterPayorIssues.MemberDiffers && f.Code != MatterPayorIssues.MatterDiscountInvalid).ToList() ?? [];
            foreach (var member in group.Members)
            {
                if (!matterIds.TryGetValue(legacyOf[member.Key], out var matterId))
                {
                    continue;
                }

                handled.Add(legacyOf[member.Key]);
                records.Add(matterId);
                var memberFindings = findings.GetValueOrDefault(member.Key)?.Where(f => f.Code is MatterPayorIssues.MemberDiffers or MatterPayorIssues.MatterDiscountInvalid) ?? [];
                issues.AddRange(groupFindings.Concat(memberFindings).Select(f => new DataIssueInput(MatterEntity, matterId, f.Code, legacyOf[member.Key], f.Value)));
            }
        }

        ReportFindings(report, findings);
        await dataIssues.SyncMigrationIssuesAsync(MatterEntity, records, issues.DistinctBy(i => (i.RecordId, i.Code)).ToList(), ct, GroupOwns);
        db.ChangeTracker.Clear();
        context.Progress($"{GroupEntity}: {report.Read} read");
    }

    /// <summary>
    /// Moves each Matter's coverage to the arrangement that bills each kind (fees and success fees: its group's; services and expenses:
    /// the group of the Caso PASTABELADO / PASTADESPESA point at, else the fees one), removes the kinds SISJURI doesn't bill, adds back a
    /// kind it bills again (from the fees row's first month), and sets the Matter discounts. Set statements per target and kind.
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
        Guid? Pointed(Caso caso, string? pointer)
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
        touched.UnionWith(arrangementOf.Values);
        return touched;
    }

    /// <summary>
    /// Arrangements left with no coverage are deactivated (they would bill nothing): the own arrangements of grouped Matters, and the
    /// batch's group arrangements whose group SISJURI undid. Either is reactivated when a later run gives it Matters again.
    /// </summary>
    private async Task DeactivateEmptiedAsync(List<string> grouped, List<Guid> clientIds, CancellationToken ct)
    {
        foreach (var chunk in grouped.Chunk(500))
        {
            var keys = chunk.ToList();
            foreach (var arrangement in await db.Arrangements.Where(a => a.LegacySource == LegalLegacySources.Matter && keys.Contains(a.LegacyId!) && a.Active && !a.Coverage.Any()).ToListAsync(ct))
            {
                arrangement.Deactivate(GroupedReason, Actor, clock.Now);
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
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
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
    /// they still do; otherwise they are kept as rounded and <paramref name="total"/> is their sum. A share that rounds to zero or less is
    /// left out (it bills nothing; the sum shows it). No Payor known: the Client's Person at 100%.
    /// </summary>
    private static List<PayorData> CentShares(List<(Guid Person, decimal Share)> known, Guid clientPerson, out decimal? total)
    {
        total = null;
        if (known.Count == 0)
        {
            return [new PayorData(clientPerson, null, 100m)];
        }

        var sum = known.Sum(k => k.Share);
        var rounded = known.Select(k => Math.Round(k.Share, 2, MidpointRounding.AwayFromZero)).ToArray();
        if (Math.Abs(sum - 100m) < 0.00001m)
        {
            var largest = Array.IndexOf(rounded, rounded.Max());
            rounded[largest] += 100m - rounded.Sum();
        }
        else
        {
            total = sum;
        }

        var payors = known.Select((k, i) => new PayorData(k.Person, null, rounded[i])).Where(p => p.Share > 0m).ToList();
        return payors.Count > 0 ? payors : [new PayorData(clientPerson, null, 100m)];
    }

    /// <summary>The method the <c>TPCOB*</c> flags name (research §4.1, the LegalDesk 12 sync's names), as the seeded Fee Type's code.</summary>
    private static string? FeeTypeFor(Caso c) => (c.Hourly, c.Fixed) switch
    {
        _ when c.NoCharge => "NCOBRAR",
        (true, true) => c.ExcessType is not null && c.ExcessWithFixed ? "MINIMO" : "MISTO",
        (false, true) => "FIXO",
        (true, false) => c.HourCap is > 0m ? "HORA-LG" : "HORA",
        _ => null,
    };

    /// <summary>The values a member must share with its mother (spec §8): currency, languages and Payors, as legacy codes.</summary>
    private static Dictionary<string, string> Signature(Caso c, List<(string Address, decimal Share)> payors) => new(StringComparer.Ordinal)
    {
        ["MOEDA"] = c.Currency ?? "",
        ["IDIOMA"] = c.Language ?? "",
        ["IDIOMA_CARTA_COB"] = c.LetterLanguage ?? "",
        ["PAGADORES"] = string.Join(",", payors.Select(p => $"{p.Address}:{p.Share.ToString("0.#######", CultureInfo.InvariantCulture)}").Order(StringComparer.Ordinal)),
    };

    private static string GroupName(Caso mother)
    {
        var name = BillingArrangement.Normalize(mother.Title ?? "");
        name = string.IsNullOrEmpty(name) ? $"Caso {mother.ClientText}/{mother.PastaText}" : name;
        return name[..Math.Min(name.Length, BillingArrangement.NameMaxLength)];
    }

    /// <summary>A SISJURI code as a key: trimmed, and without leading zeros when numeric (<c>PASTA</c> is a number; LegalDesk 12 pads the code).</summary>
    private static string Code(string text)
    {
        var t = text.Trim();
        return t.Length > 0 && t.All(char.IsAsciiDigit) ? (t.TrimStart('0') is { Length: > 0 } n ? n : "0") : t;
    }

    private static string CasoKey(string client, string pasta) => $"{Code(client)}/{Code(pasta)}";

    /// <summary>An address of the Client as the SISJURI sync codes its LegalDesk 12 Payor (<c>CAD_CLIENTEPAGADOR.CODIGO</c>).</summary>
    private static string AddressRef(string client, string address) => $"{client.Trim()}/{address.Trim()}";

    private static string InList(IEnumerable<string> values) => string.Join(", ", values.Select(v => $"'{v.Replace("'", "''", StringComparison.Ordinal)}'"));

    private sealed record Group(string Client, string Key, Caso Mother, List<Caso> Members)
    {
        public string LegacyKey => $"{Client}/{Key}";

        /// <summary>A mother/child group (PASTAMAEFILHO): presented as one Matter under the mother.</summary>
        public bool MotherChild => Members.Any(m => m.MotherChild);
    }

    /// <summary>One <c>RCR.PASTA</c> row, with the columns this step maps.</summary>
    private sealed record Caso(
        string ClientText, string PastaText, string? MotherOf, string? ContractOf, string? ServicesCaso, string? ExpensesCaso, bool ServicesNotBilled,
        bool ExpensesNotBilled, decimal? Discount, string? Address, string? Currency, string? Language, string? LetterLanguage, string? Title, bool Hourly,
        bool Fixed, bool NoCharge, string? ExcessType, bool ExcessWithFixed, decimal? HourCap)
    {
        public string Client { get; } = Code(ClientText);
        public string Key { get; } = CasoKey(ClientText, PastaText);

        /// <summary><c>decode(PASTAMAEFILHO, -1, decode(CONTRATO, -1, PASTA, CONTRATO), PASTAMAEFILHO)</c>, as a code.</summary>
        public string Group => MotherOf ?? ContractOf ?? Code(PastaText);

        public bool MotherChild => MotherOf is not null;

        public static Caso Read(IReadOnlyDictionary<string, object?> values)
        {
            string? Pointer(string column) => Text(values, column) is { } t && Code(t) != "-1" && t.Trim() != "-1" ? Code(t) : null;
            decimal? Number(string column) => values.GetValueOrDefault(column) is { } v and not DBNull ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : null;
            return new(Text(values, "COD_CLIENTE")!, Text(values, "PASTA")!, Pointer("PASTAMAEFILHO"), Pointer("CONTRATO"), Pointer("PASTABELADO"), Pointer("PASTADESPESA"),
                Text(values, "COBRARTABELADO") == "2", Text(values, "DESPESAS") == "3", Number("DESCPADRAO"), Text(values, "COD_ENDERECO"), Text(values, "MOEDA"),
                Text(values, "IDIOMA"), Text(values, "IDIOMA_CARTA_COB"), Text(values, "TITULO"), Text(values, "TPCOBHORA") == "S", Text(values, "TPCOBFIXO") == "S",
                Text(values, "TPCOBNCOBRAR") == "S", Text(values, "TIPOCOBEXCE"), Text(values, "EXCEDENTEFIXO") == "S", Number("VALORLIMITEHORA"));
        }
    }
}
