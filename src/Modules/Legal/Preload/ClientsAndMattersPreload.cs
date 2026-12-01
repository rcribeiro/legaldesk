using System.Globalization;
using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Localities.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Preload;

/// <summary>
/// Pre-load of Persons, Clients, Matters and Payors from LegalDesk 12 (docs/specs/migration-clients-matters.md). Each Matter's Payor
/// goes to its own Billing Arrangement through <see cref="IMatterBillingSetup"/> (ADR-0045 §10).
/// Re-runnable: rows are matched by legacy key. Reports carry codes and legacy IDs only, never personal data (ADR-0025).
/// </summary>
internal sealed class ClientsAndMattersPreload(
    LegalDbContext db, LegalClock clock, IDataIssues dataIssues, ILocalities localities, IEnumerable<IMatterBillingSetup> billing,
    LegalDesk.Platform.Configuration.Contracts.ITenantSettings settings) : IPreloadStep
{
    private readonly List<DataIssueInput> issues = [];
    private readonly List<(Matter Matter, string LegacyId, PayorChoice Payor)> matterPayors = [];
    private readonly Dictionary<string, HashSet<Guid>> migratedIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> matchedCities = new(StringComparer.Ordinal);
    private readonly HashSet<string> unmatchedCities = new(StringComparer.Ordinal);
    private MunicipalityMatcher municipalities = new([]);
    private HashSet<string> countries = new(StringComparer.Ordinal);
    private Dictionary<string, Guid> offices = [];
    private Dictionary<string, Guid> practiceAreas = [];
    private Dictionary<string, Guid> practiceSubareas = [];
    private Dictionary<string, Guid> clientGroups = [];

    private static async Task<Dictionary<string, Guid>> LegacyIdsAsync<T>(DbSet<T> set, string source, CancellationToken ct)
        where T : ReferenceListEntry =>
        await set.AsNoTracking().Where(e => e.LegacySource == source).ToDictionaryAsync(e => e.LegacyId!, e => e.Id, StringComparer.Ordinal, ct);

    private const string Actor = "migration";
    private const string PersonSource = "ldesk.cad_pessoa";
    private const string ClientSource = "ldesk.cad_cliente";
    private const string MatterSource = "ldesk.cad_caso";

    public string Name => "legal.clients-matters";

    public int Order => 100;

    /// <summary>Every LegalDesk 12 column this step reads (docs/specs/migration-clients-matters.md); the rest is archived only.</summary>
    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        .. Columns("CAD_PESSOA", "ID_PESSOA", "TIPO", "ESTRANGEIRO", "NOME", "NOME_FANTASIA", "CNPJCPF", "INSCRICAO_ESTADUAL", "INSCRICAO_MUNICIPAL", "EMAIL", "TELEFONE"),
        .. Columns("CAD_PESSOAENDERECO", "ID_PESSOAENDERECO", "ID_PESSOA", "LOGRADOURO", "NUMERO", "COMPLEMENTO", "BAIRRO", "CEP", "ENDERECO_INTERNACIONAL", "ID_CIDADE", "ID_ESTADO", "ID_PAIS"),
        .. Columns("CAD_CIDADE", "ID_CIDADE", "NOME", "ID_ESTADO", "CODIGO", "CODIGO2", "CODIGO_IBGE"),
        .. Columns("CAD_ESTADO", "ID_ESTADO", "SIGLA"),
        .. Columns("CAD_PAIS", "ID_PAIS", "SIGLA"),
        .. Columns("CAD_CLIENTE", "ID_CLIENTE", "ID_PESSOA", "CODIGO", "LOJA", "TIPO_CLIENTE", "SITUACAO", "NOVOS_CASOS", "CONFIDENCIAL", "OBSERVACAO_CAD",
            "ID_PESSOAENDERECO_PRINCIPAL", "DATA_ABERTURA", "DATA_ENCERRAMENTO", "ID_GRUPOEMPRESA"),
        .. Columns("CAD_CLIENTEPAGADOR", "ID_CLIENTEPAGADOR", "ID_CLIENTE", "ID_PESSOA_PAGADOR", "ID_PESSOAEND_CONTATO"),
        .. Columns("CAD_CASO", "ID_CASO", "ID_CLIENTE", "CODIGO", "ASSUNTO", "OBSERVACAO_CADASTRO", "ID_CASO_MAE", "SITUACAO_JURIDICA", "MOTIVO_ENCERRAMENTO",
            "BLOQUEIA_TIMESHEET", "BLOQUEIA_DESPESA", "BLOQUEIA_TABELADO", "CONFIDENCIAL", "ID_CLIENTEPAGADOR", "DATA_ABERTURA", "DATA_ENCERRAMENTO",
            "ID_ESCRITORIO", "ID_AREAJURIDICA", "ID_SUBAREAJURIDICA"),
    ];

    /// <summary>
    /// The legacy tables of Persons, Clients and Matters, archived with every column (ADR-0030; docs/legacy/client-matter-mapping.md):
    /// child tables not mapped yet, back-office-only tables (absent from front-office installs) and the SISJURI v11 counterparts.
    /// Logs, backups and billing tables (FATPASTA, PRE_FATPASTA, WOPASTA: Billing) are not part of it.
    /// </summary>
    public IReadOnlyCollection<string> ArchivedTables { get; } =
    [
        "CAD_CLIENTEPART", "CAD_CLIENTE_CONTATO", "CAD_CLIENTE_OBSERVACAO", "CAD_CLIENTE_TIPOATIVIDADE", "CAD_CLIENTE_TIPODESP",
        "CAD_REGRA_FATURAMENTO", "CAD_CASOPART", "CAD_CASOPART_HIST", "CAD_CASO_HIST", "CAD_CASO_OBSERVACAO", "CAD_CASO_CONDICAOEXITO",
        "CAD_CASO_PARCELAS", "CAD_CASO_TIPOATIVIDADE", "CAD_CASO_TIPODESPESA", "CAD_CASO_REVISORES", "CAD_CASOJUNCAOALOCACAO",
        "CAD_CASOJUNCAOALOCACAO_CASO", "CAD_CONTRATO", "CAD_CASO_CONTRATO", "CAD_CONTRATO_PARCELA", "CAD_CONTRATO_TIPOATIVIDADE",
        "CAD_CONTRATO_TIPODESPESA",
        "RCR.CLIENTE", "RCR.ENDERECO", "RCR.PASTA", "RCR.ORIGINACAOPASTA", "SSJR.CAD_MULTIPAYER_PASTA", "SSJR.CAD_SISCOSERV_PASTA_MULTIPAYER",
        "SSJR.CAD_PASTA_HIST", "SSJR.CAD_PASTA_TIPODESP", "SSJR.CAD_PASTA_TIPOATIV", "SSJR.CAD_PASTA_PARCELAMENTO", "SSJR.CAD_CLIENTE_CONTATO",
        "SSJR.CAD_CLIENTE_ENDERECO_CONTATO",
    ];

    /// <summary>The Intentional Divergences of this mapping (docs/specs/migration-clients-matters.md), explained in the Migration Report.</summary>
    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new("branch-code", "spec:clients-matters"), // a CODIGO with several LOJAs becomes CODIGO-LOJA: codes are unique
        new("tariffed-block-dropped", "spec:clients-matters"), // no block of tariffed (flat-fee) entries in this slice
    ];

    private static IEnumerable<string> Columns(string table, params string[] columns) => columns.Select(c => $"{table}.{c}");

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        issues.Clear();
        matterPayors.Clear();
        migratedIds.Clear();
        matchedCities.Clear();
        unmatchedCities.Clear();
        municipalities = new MunicipalityMatcher(await localities.AllMunicipalitiesAsync(ct));
        countries = (await localities.CountriesAsync(ct)).Select(c => c.IsoCode).ToHashSet(StringComparer.Ordinal);
        var s = context.Source.Schema;
        // Persons behind a Client, a Payor or a Professional (the Time & Expense step maps the Professional itself, ADR-0033).
        var used = $"(SELECT id_pessoa FROM {s}.cad_cliente UNION SELECT id_pessoa_pagador FROM {s}.cad_clientepagador UNION SELECT id_pessoa FROM {s}.cad_profissional)";

        // CAD_CIDADE.CODIGO_IBGE came with a later LegalDesk 12 update: older installs don't have it, so it is read when present.
        // The city's own state is preferred to the address's for matching by name (ADR-0032).
        var ibgeCode = await HasColumnAsync(context, "CAD_CIDADE", "CODIGO_IBGE", ct) ? "ci.codigo_ibge" : "CAST(NULL AS VARCHAR2(7))";
        var city = $"ci.id_cidade AS id_cidade, ci.nome AS cidade, ci.codigo AS codigo_cidade, ci.codigo2 AS codigo2_cidade, {ibgeCode} AS codigo_ibge, COALESCE(ec.sigla, es.sigla) AS estado, pa.sigla AS pais";
        var cityJoins = $"""
            LEFT JOIN {s}.cad_cidade ci ON ci.id_cidade = e.id_cidade
            LEFT JOIN {s}.cad_estado ec ON ec.id_estado = ci.id_estado
            LEFT JOIN {s}.cad_estado es ON es.id_estado = e.id_estado
            LEFT JOIN {s}.cad_pais pa ON pa.id_pais = e.id_pais
            """;

        var addresses = await ReadAsync(context, $"""
            SELECT e.id_pessoaendereco, e.id_pessoa, e.logradouro, e.numero, e.complemento, e.bairro, e.cep, e.endereco_internacional,
                   {city}
            FROM {s}.cad_pessoaendereco e
            {cityJoins}
            WHERE e.id_pessoa IN {used}
            ORDER BY e.id_pessoaendereco
            """, ct);
        // The SISJURI v11 sync files each payor's billing address under a stand-in contact Person (CAD_PESSOA codigo
        // "<client>/<address>C") and leaves the payor Person without one (Sync com Sisjuri.sql, trigger on RCR.ENDERECO).
        // That address is the payor's billing address, so it moves to the payor Person, keeping its legacy ID.
        var have = addresses.Select(a => (a.Text("ID_PESSOA"), a.Text("ID_PESSOAENDERECO"))).ToHashSet();
        addresses.AddRange((await ReadAsync(context, $"""
            SELECT DISTINCT e.id_pessoaendereco, pg.id_pessoa_pagador AS id_pessoa, e.logradouro, e.numero, e.complemento, e.bairro, e.cep,
                   e.endereco_internacional, {city}
            FROM {s}.cad_clientepagador pg
            JOIN {s}.cad_pessoaendereco e ON e.id_pessoaendereco = pg.id_pessoaend_contato
            {cityJoins}
            WHERE e.id_pessoa <> pg.id_pessoa_pagador
            ORDER BY e.id_pessoaendereco
            """, ct)).Where(a => have.Add((a.Text("ID_PESSOA"), a.Text("ID_PESSOAENDERECO")))));
        var clientRows = await ReadAsync(context, $"""
            SELECT c.id_cliente, c.id_pessoa, c.codigo, c.loja, c.tipo_cliente, c.situacao, c.novos_casos, c.confidencial, c.observacao_cad,
                   c.id_pessoaendereco_principal, c.id_grupoempresa,
                   (SELECT g.id_grupoempresa FROM {s}.cad_grupoempresa g WHERE g.id_grupoempresa = c.id_grupoempresa) AS grupoempresa_existe,
                   TO_CHAR(c.data_abertura AT TIME ZONE 'America/Sao_Paulo', 'YYYY-MM-DD') AS aberto_em,
                   TO_CHAR(c.data_encerramento AT TIME ZONE 'America/Sao_Paulo', 'YYYY-MM-DD') AS encerrado_em,
                   (SELECT TO_CHAR(MAX(m.data_encerramento) AT TIME ZONE 'America/Sao_Paulo', 'YYYY-MM-DD')
                    FROM {s}.cad_caso m WHERE m.id_cliente = c.id_cliente) AS ultimo_encerramento_caso,
                   (SELECT TO_CHAR(MIN(m.data_abertura) AT TIME ZONE 'America/Sao_Paulo', 'YYYY-MM-DD')
                    FROM {s}.cad_caso m WHERE m.id_cliente = c.id_cliente) AS primeira_abertura_caso,
                   (SELECT COUNT(DISTINCT x.loja) FROM {s}.cad_cliente x WHERE x.codigo = c.codigo) AS lojas
            FROM {s}.cad_cliente c
            ORDER BY c.id_cliente
            """, ct);

        // The Reference Lists migrated by step 90 (ReferenceListsPreload), by legacy key.
        offices = await LegacyIdsAsync(db.Offices, ReferenceListsPreload.OfficeSource, ct);
        practiceAreas = await LegacyIdsAsync(db.PracticeAreas, ReferenceListsPreload.PracticeAreaSource, ct);
        practiceSubareas = await LegacyIdsAsync(db.PracticeSubareas, ReferenceListsPreload.PracticeSubareaSource, ct);
        clientGroups = await LegacyIdsAsync(db.ClientGroups, ReferenceListsPreload.ClientGroupSource, ct);
        var persons = await LoadPersonsAsync(context, s, used, addresses, clientRows, ct);
        // How many legacy cities (CAD_CIDADE rows used by migrated addresses) matched an IBGE Municipality, also in a dry run.
        var personTotals = context.Report.For("person").Totals;
        personTotals["cities:matched"] = matchedCities.Count;
        personTotals["cities:unmatched"] = unmatchedCities.Except(matchedCities).Count();
        var clients = await LoadClientsAsync(context, clientRows, persons, ct);
        await LoadMattersAsync(context, s, clients, persons, ct);

        if (!context.DryRun)
        {
            await db.SaveChangesAsync(ct);
            await AdvanceCountersAsync(clients.Values, ct);

            // Each Matter's Payor goes to its own Billing Arrangement (ADR-0045 §10), once the Matters are saved.
            var migrated = matterPayors.Select(x => new MigratedMatter(x.Matter.Id, x.Matter.Number, x.Matter.Title, x.Matter.OpenedOn, x.Matter.ClientId,
                MatterSource, x.LegacyId, x.Payor.PersonId, x.Payor.AddressId)).ToList();
            foreach (var setup in billing)
            {
                await setup.SyncMigratedMattersAsync(migrated, ct);
            }

            // Data Issues for the Tenant (ADR-0028); issues no longer raised for a migrated record were fixed in the legacy.
            foreach (var (entity, ids) in migratedIds)
            {
                // The Professional references' issues belong to step 205 (ProfessionalReferencesPreload): never resolved here.
                await dataIssues.SyncMigrationIssuesAsync(entity, ids, issues.Where(i => i.Entity == entity).ToList(), ct,
                    owns: code => !ProfessionalReferencesPreload.Codes.Contains(code) && !MatterPayorIssues.RaisedByBillingPreload.Contains(code));
            }
        }
        await TotalsAsync(context, ct);
    }

    /// <summary>Whether a legacy table has a column (installs differ by the LegalDesk 12 updates applied). Names are constants.</summary>
    private static async Task<bool> HasColumnAsync(PreloadContext context, string table, string column, CancellationToken ct)
    {
        var rows = await ReadAsync(context, $"""
            SELECT COUNT(*) AS n FROM all_tab_columns
            WHERE owner = UPPER('{context.Source.Schema}') AND table_name = '{table}' AND column_name = '{column}'
            """, ct);
        return rows.Count == 1 && rows[0].Number("N") > 0;
    }

    private async Task<Dictionary<string, Person>> LoadPersonsAsync(
        PreloadContext context, string s, string used, List<Row> addressRows, List<Row> clientRows, CancellationToken ct)
    {
        var report = context.Report.For("person");
        var mainAddress = clientRows.Where(c => c.Text("ID_PESSOAENDERECO_PRINCIPAL") is not null)
            .GroupBy(c => c.Text("ID_PESSOA")!).ToDictionary(g => g.Key, g => g.First().Text("ID_PESSOAENDERECO_PRINCIPAL")!);
        var addressesByPerson = addressRows.GroupBy(a => a.Text("ID_PESSOA")!).ToDictionary(g => g.Key, g => g.ToList());
        var existing = await db.Persons.AsSplitQuery().Where(p => p.LegacySource == PersonSource).ToDictionaryAsync(p => p.LegacyId!, ct);
        var result = new Dictionary<string, Person>(StringComparer.Ordinal);

        // Persons the Tenant merged (ADR-0028) stay as tombstones: their legacy rows resolve to the kept Person, which also
        // keeps the addresses it received from them, so a rerun or the Delta never undoes a merge.
        var survivorOf = await SurvivorsAsync(existing.Values, ct);
        foreach (var (legacyId, tombstone) in existing.Where(e => e.Value.MergedIntoId is not null))
        {
            var survivor = survivorOf[tombstone.Id];
            if (survivor.LegacySource == PersonSource && survivor.LegacyId is { } keptLegacyId && addressesByPerson.Remove(legacyId, out var moved))
            {
                addressesByPerson[keptLegacyId] = [.. addressesByPerson.GetValueOrDefault(keptLegacyId) ?? [], .. moved];
            }
        }

        foreach (var row in await ReadAsync(context, $"""
            SELECT p.id_pessoa, p.tipo, p.estrangeiro, p.nome, p.nome_fantasia, p.cnpjcpf, p.inscricao_estadual, p.inscricao_municipal,
                   p.email, p.telefone
            FROM {s}.cad_pessoa p
            WHERE p.id_pessoa IN {used}
            ORDER BY p.id_pessoa
            """, ct))
        {
            report.CountRead();
            var legacyId = row.Text("ID_PESSOA")!;
            if (existing.TryGetValue(legacyId, out var tombstone) && tombstone.MergedIntoId is not null)
            {
                result[legacyId] = survivorOf[tombstone.Id];
                report.CountMerged();
                continue;
            }
            var issues = new List<(string Code, string LegacyId, string? Value)>();
            var email = row.Text("EMAIL");
            if (email is not null && !System.Net.Mail.MailAddress.TryCreate(email, out _))
            {
                issues.Add((LegalDataIssues.InvalidEmail, legacyId, email));
                email = null;
            }
            var addresses = Addresses(report, addressesByPerson.GetValueOrDefault(legacyId) ?? [], mainAddress.GetValueOrDefault(legacyId), issues, legacyId);
            var data = new PersonData(KindOf(row), row.Text("NOME") ?? "", row.Text("NOME_FANTASIA"), row.Text("CNPJCPF"),
                row.Text("INSCRICAO_ESTADUAL"), row.Text("INSCRICAO_MUNICIPAL"), email, row.Text("TELEFONE"), addresses);

            // Every Person is migrated (ADR-0028): what the legacy data gets wrong is repaired as far as the model allows and
            // raised as a Data Issue, with the legacy value, for the Tenant to fix before or after the Cutover.
            data = Repair(data, legacyId, issues);
            if (PersonValidator.Validate(data, needsMunicipality: NoMunicipalityCheck).Where(p => !(p.Path == "person.taxId" && p.Code == "required")).FirstOrDefault() is { } problem)
            {
                report.Problem(ProblemCode(problem), legacyId, $"{data.Name}; {data.TaxId}"); // unexpected: a repair is missing
                continue;
            }

            if (existing.TryGetValue(legacyId, out var person))
            {
                person.Update(data, Actor, clock.Now);
                report.CountUpdated();
            }
            else
            {
                person = Person.Create(data, Actor, clock.Now);
                person.SetLegacyKey(PersonSource, legacyId);
                db.Persons.Add(person);
                report.CountCreated();
            }
            result[legacyId] = person;
            Track(LegalDataIssues.Person, person.Id);
            foreach (var (code, id, value) in issues)
            {
                Raise(report, LegalDataIssues.Person, person.Id, code, id, value);
            }
        }

        // Rows sharing a CPF/CNPJ are all migrated, never merged (ADR-0028); the Tenant merges them with the merge tool.
        // Counted per Person, so rows the Tenant already merged are one Person, not duplicates.
        var people = result.GroupBy(r => r.Value).Select(g => (Person: g.Key, LegacyId: g.Key.LegacyId ?? g.First().Key));
        foreach (var group in people.Where(p => p.Person.Kind != PersonKind.Foreign && p.Person.TaxId is not null)
            .GroupBy(p => p.Person.TaxId!, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            foreach (var (person, legacyId) in group)
            {
                var others = string.Join(", ", group.Select(o => o.LegacyId).Where(o => o != legacyId).Order(StringComparer.Ordinal));
                Raise(report, LegalDataIssues.Person, person.Id, LegalDataIssues.PossibleDuplicate, legacyId, $"{group.Key} (legacy: {others})");
            }
        }
        return result;
    }

    /// <summary>For each Person, the one it was (finally) merged into, or itself; follows chains of merges.</summary>
    private async Task<Dictionary<Guid, Person>> SurvivorsAsync(IEnumerable<Person> persons, CancellationToken ct)
    {
        var byId = persons.ToDictionary(p => p.Id);
        while (byId.Values.Select(p => p.MergedIntoId).OfType<Guid>().Where(id => !byId.ContainsKey(id)).Distinct().ToList() is { Count: > 0 } missing)
        {
            foreach (var kept in await db.Persons.AsSplitQuery().Where(p => missing.Contains(p.Id)).ToListAsync(ct))
            {
                byId[kept.Id] = kept;
            }
        }

        Person Final(Person p)
        {
            while (p.MergedIntoId is { } next && byId.TryGetValue(next, out var kept))
            {
                p = kept;
            }

            return p;
        }

        return byId.Values.ToDictionary(p => p.Id, Final);
    }

    /// <summary>Repairs what the validator would refuse, raising one Data Issue per repair.</summary>
    private static PersonData Repair(PersonData data, string legacyId, List<(string Code, string LegacyId, string? Value)> issues)
    {
        foreach (var problem in PersonValidator.Validate(data, needsMunicipality: NoMunicipalityCheck))
        {
            var field = problem.Path[(problem.Path.LastIndexOf('.') + 1)..];
            switch (field, problem.Code)
            {
                case ("taxId", "invalid-cpf" or "invalid-cnpj"):
                    issues.Add((LegalDataIssues.InvalidTaxId, legacyId, data.TaxId));
                    data = data with { TaxId = null };
                    break;
                case ("taxId", "required"):
                    issues.Add((LegalDataIssues.MissingTaxId, legacyId, null));
                    break;
                case ("name", "required"):
                    issues.Add((LegalDataIssues.MissingName, legacyId, null));
                    data = data with { Name = LegalDataIssues.NoNamePlaceholder };
                    break;
                case (_, "too-long"):
                    issues.Add(($"truncated-{Kebab(field)}", legacyId, Field(data, field)));
                    data = Truncate(data, field);
                    break;
            }
        }

        return data;
    }

    private static string? Field(PersonData data, string field) => field switch
    {
        "name" => data.Name,
        "tradeName" => data.TradeName,
        "stateRegistration" => data.StateRegistration,
        "municipalRegistration" => data.MunicipalRegistration,
        "phone" => data.Phone,
        _ => null,
    };

    private static PersonData Truncate(PersonData data, string field) => field switch
    {
        "name" => data with { Name = data.Name.Trim()[..255] },
        "tradeName" => data with { TradeName = data.TradeName!.Trim()[..200] },
        "stateRegistration" => data with { StateRegistration = data.StateRegistration!.Trim()[..30] },
        "municipalRegistration" => data with { MunicipalRegistration = data.MunicipalRegistration!.Trim()[..30] },
        "phone" => data with { Phone = data.Phone!.Trim()[..60] },
        _ => data,
    };

    private static string Kebab(string field) => string.Concat(field.Select(c => char.IsUpper(c) ? "-" + char.ToLowerInvariant(c) : c.ToString()));

    private static PersonKind KindOf(Row row) => row.Text("ESTRANGEIRO") == "S" ? PersonKind.Foreign : row.Text("TIPO") switch
    {
        "F" => PersonKind.Individual,
        "E" => PersonKind.Foreign,
        _ => PersonKind.Company,
    };

    /// <summary>A stable code naming the field, e.g. <c>required-street</c> (the report has no values, so the code must say which field).</summary>
    private static string ProblemCode(FieldProblem problem) => problem.Code switch
    {
        "required" => "required-" + Kebab(problem.Path[(problem.Path.LastIndexOf('.') + 1)..]),
        var other => other,
    };

    /// <summary>A Brazilian address without a Municipality is raised as <c>unknown-municipality</c> while reading it, not refused.</summary>
    private static bool NoMunicipalityCheck(AddressData address) => false;

    private List<AddressData> Addresses(EntityReport report, List<Row> rows, string? mainLegacyId, List<(string Code, string LegacyId, string? Value)> issues, string personLegacyId)
    {
        var result = new List<AddressData>();
        foreach (var a in rows)
        {
            var street = a.Text("LOGRADOURO") ?? a.Text("ENDERECO_INTERNACIONAL");
            if (street is null)
            {
                // Kept in the Legacy Archive; the Person gets a Data Issue to add the address again.
                issues.Add((LegalDataIssues.AddressWithoutStreet, a.Text("ID_PESSOAENDERECO")!, Join(a.Text("CEP"), a.Text("CIDADE"), a.Text("ESTADO"))));
                continue;
            }
            var country = Country(a.Text("PAIS"));
            if (country is null)
            {
                issues.Add((LegalDataIssues.UnknownCountry, a.Text("ID_PESSOAENDERECO")!, a.Text("PAIS")));
                country = "BR";
            }
            var municipality = country == "BR" ? MatchMunicipality(report, a, issues) : null;
            result.Add(new AddressData(street, a.Text("NUMERO"), a.Text("COMPLEMENTO"), a.Text("BAIRRO"), a.Text("CEP"), a.Text("CIDADE"),
                a.Text("ESTADO"), country, Main: false, LegacyId: a.Text("ID_PESSOAENDERECO"), MunicipalityCode: municipality));
        }
        if (result.Count == 0)
        {
            return result;
        }

        var main = result.FindIndex(r => r.LegacyId == mainLegacyId);
        if (main < 0)
        {
            main = 0;
            if (mainLegacyId is not null)
            {
                issues.Add((LegalDataIssues.MainAddressNotFound, personLegacyId, mainLegacyId));
            }
        }
        result[main] = result[main] with { Main = true };
        return result;
    }

    /// <summary>
    /// The IBGE Municipality of a Brazilian legacy address (ADR-0032). Unmatched, the address keeps its city and state text,
    /// with Data Issue <c>unknown-municipality</c> holding them. Counted per address and per legacy city (ids and counts only).
    /// </summary>
    private string? MatchMunicipality(EntityReport report, Row a, List<(string Code, string LegacyId, string? Value)> issues)
    {
        var match = municipalities.Match(new LegacyCity(a.Text("CODIGO_IBGE"), a.Text("CODIGO_CIDADE"), a.Text("CODIGO2_CIDADE"), a.Text("CIDADE"), a.Text("ESTADO")));
        var cityId = a.Text("ID_CIDADE");
        switch (match.Kind)
        {
            case MunicipalityMatchKind.IbgeCode:
                report.Count("municipality:by-ibge-code");
                break;
            case MunicipalityMatchKind.LegacyCode:
                report.Count("municipality:by-legacy-code");
                break;
            case MunicipalityMatchKind.NameAndUf:
                report.Count("municipality:by-name");
                break;
            default:
                report.Count("municipality:unmatched");
                issues.Add((LegalDataIssues.UnknownMunicipality, a.Text("ID_PESSOAENDERECO")!, Join(a.Text("CIDADE"), a.Text("ESTADO"), a.Text("CODIGO_IBGE"))));
                break;
        }

        if (cityId is not null)
        {
            (match.Code is null ? unmatchedCities : matchedCities).Add(cityId);
        }

        return match.Code;
    }

    private static string? Join(params string?[] parts) => string.Join(", ", parts.OfType<string>()) is { Length: > 0 } joined ? joined : null;

    /// <summary>ISO alpha-2 from the legacy country code; Brazil when absent; null when it is no ISO 3166-1 country.</summary>
    private string? Country(string? code) => code?.Trim().ToUpperInvariant() switch
    {
        null or "" or "BR" or "BRA" or "BRASIL" or "1058" => "BR",
        { Length: 2 } two when countries.Contains(two) => two,
        _ => null,
    };

    private async Task<Dictionary<string, Client>> LoadClientsAsync(
        PreloadContext context, List<Row> rows, Dictionary<string, Person> persons, CancellationToken ct)
    {
        var report = context.Report.For("client");
        var existing = await db.Clients.Where(c => c.LegacySource == ClientSource).ToDictionaryAsync(c => c.LegacyId!, ct);
        var result = new Dictionary<string, Client>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            report.CountRead();
            var legacyId = row.Text("ID_CLIENTE")!;
            var code = row.Text("CODIGO") ?? "";
            if (code.StartsWith('-'))
            {
                report.Problem("temporary-code", legacyId, code);
                continue;
            }
            if (!persons.TryGetValue(row.Text("ID_PESSOA") ?? "", out var person))
            {
                report.Problem("person-not-migrated", legacyId, code);
                continue;
            }
            if (row.Number("LOJAS") > 1 && row.Text("LOJA") is { } loja)
            {
                code = $"{code}-{loja}";
                report.Warning("branch-code", legacyId);
            }
            // DATA_ABERTURA is NOT NULL in LegalDesk 12; if a copy still lacks it, the row is migrated anyway (ADR-0028):
            // the earliest open date of its Matters, otherwise today, with a Data Issue.
            var openDateInferred = row.Date("ABERTO_EM") is null;
            var openedOn = row.Date("ABERTO_EM") ?? row.Date("PRIMEIRA_ABERTURA_CASO") ?? clock.Today;
            var closed = row.Text("SITUACAO") == "E";
            var closedOn = row.Date("ENCERRADO_EM");
            var closeDateInferred = closed && closedOn is null;
            if (closeDateInferred)
            {
                // Closed without a date in LegalDesk 12: the latest close date of its Matters, otherwise its open date.
                closedOn = row.Date("ULTIMO_ENCERRAMENTO_CASO") is { } last && last > openedOn ? last : openedOn;
            }
            var stage = row.Text("TIPO_CLIENTE") switch { "S" => ClientStage.Lead, "P" => ClientStage.Prospect, _ => ClientStage.Active };
            var group = Entry(context, clientGroups, row.Text("ID_GRUPOEMPRESA"), row.Text("GRUPOEMPRESA_EXISTE"), LegalDataIssues.ClientGroupNotFound, out var groupIssue);
            var data = new ClientData(stage, openedOn, row.Text("NOVOS_CASOS") != "N", row.Text("CONFIDENCIAL") == "S", row.Text("OBSERVACAO_CAD"), null,
                ClientGroupId: group);

            if (existing.TryGetValue(legacyId, out var client))
            {
                // Keep values set in the new platform, and the Responsible Partner (step 205 maps it).
                client.Update(data with { CustomFields = client.CustomFields, ResponsiblePartnerId = client.ResponsiblePartnerId }, Actor, clock.Now);
                report.CountUpdated();
            }
            else
            {
                client = Client.Create(code, person, data, Actor, clock.Now);
                client.SetLegacyKey(ClientSource, legacyId);
                db.Clients.Add(client);
                report.CountCreated();
            }
            client.ApplyLegacyState(code, closed ? OpenStatus.Closed : OpenStatus.Open, closedOn);
            result[legacyId] = client;
            Track(LegalDataIssues.Client, client.Id);
            if (groupIssue is { } gi)
            {
                Raise(report, LegalDataIssues.Client, client.Id, gi.Code, legacyId, gi.Value);
            }
            if (openDateInferred)
            {
                Raise(report, LegalDataIssues.Client, client.Id, LegalDataIssues.OpenDateInferred, legacyId, openedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            }
            if (closeDateInferred)
            {
                Raise(report, LegalDataIssues.Client, client.Id, LegalDataIssues.CloseDateInferred, legacyId, closedOn!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            }
        }
        return result;
    }

    private async Task LoadMattersAsync(PreloadContext context, string s, Dictionary<string, Client> clients, Dictionary<string, Person> persons, CancellationToken ct)
    {
        var report = context.Report.For("matter");
        var payors = (await ReadAsync(context, $"SELECT id_clientepagador, id_pessoa_pagador, id_pessoaend_contato FROM {s}.cad_clientepagador", ct))
            .ToDictionary(p => p.Text("ID_CLIENTEPAGADOR")!, StringComparer.Ordinal);
        // Owner of every payor contact address (ids only), to tell why a contact address is not the payor's.
        var addressOwners = (await ReadAsync(context, $"""
            SELECT e.id_pessoaendereco, e.id_pessoa FROM {s}.cad_pessoaendereco e
            WHERE e.id_pessoaendereco IN (SELECT id_pessoaend_contato FROM {s}.cad_clientepagador)
            """, ct)).ToDictionary(r => r.Text("ID_PESSOAENDERECO")!, r => r.Text("ID_PESSOA")!, StringComparer.Ordinal);
        var existing = await db.Matters.Where(m => m.LegacySource == MatterSource).ToDictionaryAsync(m => m.LegacyId!, ct);
        var titles = await db.Matters.Where(m => m.LegacySource != MatterSource || m.LegacySource == null)
            .Select(m => new { m.ClientId, m.NormalizedTitle }).ToListAsync(ct);
        var takenTitles = titles.GroupBy(t => t.ClientId).ToDictionary(g => g.Key, g => g.Select(t => t.NormalizedTitle).ToHashSet(StringComparer.Ordinal));
        var migrated = new Dictionary<string, (Matter Matter, string? Parent)>(StringComparer.Ordinal);
        // The Matter Code format the numbering step set (ADR-0049 §6); legacy numbers are kept as they are (ADR-0016).
        var format = (await NumberingPolicy.ReadAsync(settings, ct)).Format;
        // The Matter Code keys already taken, so a migrated code another Matter has is flagged, not a failed save: the keys of
        // the Matters created in the platform (few before the Cutover) and those this run writes, as 64-bit hashes (8 bytes
        // each, never every key's text in memory; a false match among 3 million keys is far below one in a million).
        var codeKeys = new HashSet<ulong>();
        await foreach (var key in db.Matters.AsNoTracking().Where(m => m.LegacySource != MatterSource || m.LegacySource == null)
            .Select(m => m.CodeKey).AsAsyncEnumerable().WithCancellation(ct))
        {
            codeKeys.Add(KeyHash(key));
        }


        foreach (var row in await ReadAsync(context, $"""
            SELECT m.id_caso, m.id_cliente, m.codigo, m.assunto, m.observacao_cadastro, m.id_caso_mae, m.situacao_juridica, m.motivo_encerramento,
                   m.bloqueia_timesheet, m.bloqueia_despesa, m.bloqueia_tabelado, m.confidencial, m.id_clientepagador,
                   m.id_escritorio, m.id_areajuridica, m.id_subareajuridica,
                   (SELECT e.id_escritorio FROM {s}.cad_escritorio e WHERE e.id_escritorio = m.id_escritorio) AS escritorio_existe,
                   (SELECT a.id_areajuridica FROM {s}.cad_areajuridica a WHERE a.id_areajuridica = m.id_areajuridica) AS area_existe,
                   (SELECT u.id_subareajuridica FROM {s}.cad_subareajuridica u WHERE u.id_subareajuridica = m.id_subareajuridica) AS subarea_existe,
                   TO_CHAR(m.data_abertura AT TIME ZONE 'America/Sao_Paulo', 'YYYY-MM-DD') AS aberto_em,
                   TO_CHAR(m.data_encerramento AT TIME ZONE 'America/Sao_Paulo', 'YYYY-MM-DD') AS encerrado_em,
                   TO_CHAR(m.data_alteracao AT TIME ZONE 'America/Sao_Paulo', 'YYYY-MM-DD') AS alterado_em
            FROM {s}.cad_caso m
            ORDER BY m.id_cliente, m.codigo, m.id_caso
            """, ct))
        {
            report.CountRead();
            var legacyId = row.Text("ID_CASO")!;
            var number = row.Text("CODIGO") ?? "";
            if (number.StartsWith('-'))
            {
                report.Problem("temporary-code", legacyId);
                continue;
            }
            if (!clients.TryGetValue(row.Text("ID_CLIENTE") ?? "", out var client))
            {
                report.Problem("client-not-migrated", legacyId);
                continue;
            }
            // Every Matter is migrated (ADR-0028); dates the legacy lacks are inferred and flagged as Data Issues:
            // an open date from its Client's (DATA_ABERTURA is NOT NULL in LegalDesk 12, so this is defensive), and a close
            // date from the Matter's last change (DATA_ALTERACAO, normally the closing itself), never before the open date.
            var dateIssues = new List<(string Code, string LegacyId, string? Value)>();
            var openedOn = row.Date("ABERTO_EM") ?? client.OpenedOn;
            if (row.Date("ABERTO_EM") is null)
            {
                dateIssues.Add((LegalDataIssues.OpenDateInferred, legacyId, openedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            }
            var closed = row.Text("SITUACAO_JURIDICA") == "E";
            var closedOn = row.Date("ENCERRADO_EM");
            if (closed && closedOn is null)
            {
                closedOn = row.Date("ALTERADO_EM") is { } changed && changed >= openedOn ? changed : openedOn;
                dateIssues.Add((LegalDataIssues.CloseDateInferred, legacyId, closedOn.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            }

            var title = (row.Text("ASSUNTO") ?? "").Trim();
            var found = new List<(string Code, string LegacyId, string? Value)>(dateIssues);
            var seen = takenTitles.TryGetValue(client.Id, out var set) ? set : takenTitles[client.Id] = new HashSet<string>(StringComparer.Ordinal);
            if (!seen.Add(Matter.Normalize(title)))
            {
                found.Add((LegalDataIssues.DuplicateTitle, legacyId, title));
                title = $"{title} ({number})";
                seen.Add(Matter.Normalize(title));
            }
            if (row.Text("BLOQUEIA_TABELADO") == "S")
            {
                report.Warning("tariffed-block-dropped", legacyId);
            }

            var payor = Payor(row.Text("ID_CLIENTEPAGADOR"), payors, addressOwners, persons, client, found, legacyId);
            // Office, Practice Area and sub-area by legacy key; one the Pre-load can't find leaves the field empty (Data Issue).
            var office = Entry(context, offices, row.Text("ID_ESCRITORIO"), row.Text("ESCRITORIO_EXISTE"), LegalDataIssues.OfficeNotFound, out var officeIssue);
            var area = Entry(context, practiceAreas, row.Text("ID_AREAJURIDICA"), row.Text("AREA_EXISTE"), LegalDataIssues.PracticeAreaNotFound, out var areaIssue);
            var subarea = Entry(context, practiceSubareas, row.Text("ID_SUBAREAJURIDICA"), row.Text("SUBAREA_EXISTE"), LegalDataIssues.PracticeSubareaNotFound, out var subareaIssue);
            foreach (var issue in new[] { officeIssue, areaIssue, subareaIssue }.OfType<(string Code, string Value)>())
            {
                found.Add((issue.Code, legacyId, issue.Value));
            }

            var data = new MatterData(title, row.Text("OBSERVACAO_CADASTRO"), null, openedOn, row.Text("CONFIDENCIAL") == "S", null,
                OfficeId: office, PracticeAreaId: area, PracticeSubareaId: subarea);
            var timeBlocked = row.Text("BLOQUEIA_TIMESHEET") == "S";
            var expensesBlocked = row.Text("BLOQUEIA_DESPESA") == "S";

            if (existing.TryGetValue(legacyId, out var matter))
            {
                // Keep values set in the new platform, and the Professionals (step 205 maps them).
                matter.Update(data with
                {
                    CustomFields = matter.CustomFields,
                    ResponsiblePartnerId = matter.ResponsiblePartnerId,
                    RequestingProfessionalId = matter.RequestingProfessionalId,
                    OriginatingProfessionalId = matter.OriginatingProfessionalId,
                    ReviewerProfessionalId = matter.ReviewerProfessionalId,
                }, Actor, clock.Now);
                matter.ApplyCode(format, client.Code);
                report.CountUpdated();
            }
            else
            {
                matter = Matter.Create(client, number, format, data, Actor, clock.Now);
                matter.SetLegacyKey(MatterSource, legacyId);
                db.Matters.Add(matter);
                report.CountCreated();
                AddHistory(matter, closed, closedOn, row.Text("MOTIVO_ENCERRAMENTO"), timeBlocked, expensesBlocked);
            }
            if (!codeKeys.Add(KeyHash(matter.CodeKey)))
            {
                found.Add((LegalDataIssues.CodeCollision, legacyId, matter.Code));
                matter.DisambiguateCode(legacyId);
                codeKeys.Add(KeyHash(matter.CodeKey));
            }
            matter.ApplyLegacyState(closed ? OpenStatus.Closed : OpenStatus.Open, closedOn, timeBlocked, expensesBlocked, active: true);
            migrated[legacyId] = (matter, row.Text("ID_CASO_MAE"));
            matterPayors.Add((matter, legacyId, payor));
            Track(LegalDataIssues.Matter, matter.Id);
            foreach (var (code, id, value) in found)
            {
                Raise(report, LegalDataIssues.Matter, matter.Id, code, id, value);
            }
        }

        // Parents last, once every Matter has its new id.
        foreach (var (legacyId, (matter, parent)) in migrated)
        {
            if (parent is null)
            {
                matter.SetParent(null);
                continue;
            }
            if (migrated.TryGetValue(parent, out var p) && p.Matter.ClientId == matter.ClientId && p.Matter.Id != matter.Id)
            {
                matter.SetParent(p.Matter.Id);
            }
            else
            {
                matter.SetParent(null);
                Raise(report, LegalDataIssues.Matter, matter.Id, LegalDataIssues.InvalidParent, legacyId, parent);
            }
        }
    }

    /// <summary>The Person paying a migrated Matter at 100%, at a billing address of its own.</summary>
    private sealed record PayorChoice(Guid PersonId, Guid? AddressId);

    private static PayorChoice Payor(
        string? payorId, Dictionary<string, Row> payors, Dictionary<string, string> addressOwners, Dictionary<string, Person> persons, Client client,
        List<(string Code, string LegacyId, string? Value)> found, string legacyId)
    {
        if (payorId is not null && payors.TryGetValue(payorId, out var p) && persons.TryGetValue(p.Text("ID_PESSOA_PAGADOR") ?? "", out var person))
        {
            var contact = p.Text("ID_PESSOAEND_CONTATO");
            var address = person.Addresses.FirstOrDefault(a => a.LegacyId == contact);
            if (address is null)
            {
                // Rare now that contact addresses move to the payor; say why, and use the payor's main address.
                found.Add((contact is not null && addressOwners.TryGetValue(contact, out var owner) && owner != p.Text("ID_PESSOA_PAGADOR")
                    ? LegalDataIssues.PayorContactAddressOfOtherPerson
                    : LegalDataIssues.PayorAddressNotFound, legacyId, contact));
            }

            return new PayorChoice(person.Id, (address ?? person.Addresses.FirstOrDefault(a => a.Main))?.Id);
        }
        found.Add((LegalDataIssues.PayorFallbackToClient, legacyId, payorId));
        return new PayorChoice(client.PersonId, client.Person.Addresses.FirstOrDefault(a => a.Main)?.Id);
    }

    /// <summary>
    /// The Reference List entry migrated from <paramref name="legacyId"/>; when there is none, a Data Issue with the legacy value.
    /// In a dry run nothing was written by step 90, so the legacy row's existence (<paramref name="legacyRow"/>) decides.
    /// </summary>
    private static Guid? Entry(
        PreloadContext context, IReadOnlyDictionary<string, Guid> entries, string? legacyId, string? legacyRow, string code, out (string Code, string Value)? issue)
    {
        issue = null;
        if (legacyId is null)
        {
            return null;
        }

        if (entries.TryGetValue(legacyId, out var id))
        {
            return id;
        }

        if (context.DryRun && legacyRow is not null)
        {
            return null;
        }

        issue = (code, legacyId);
        return null;
    }

    private void Track(string entity, Guid id) =>
        (migratedIds.TryGetValue(entity, out var ids) ? ids : migratedIds[entity] = []).Add(id);

    /// <summary>A Data Issue for the Tenant (written after the load) and its code in the shareable report (codes only).</summary>
    private void Raise(EntityReport report, string entity, Guid recordId, string code, string legacyId, string? legacyValue)
    {
        report.Issue(code, legacyId);
        issues.Add(new DataIssueInput(entity, recordId, code, legacyId, legacyValue));
    }

    /// <summary>On first migration only: the legacy close reason and blocks become history entries by "migration".</summary>
    private void AddHistory(Matter matter, bool closed, DateOnly? closedOn, string? reason, bool timeBlocked, bool expensesBlocked)
    {
        var now = clock.Now;
        if (closed)
        {
            var at = new DateTimeOffset(closedOn!.Value.ToDateTime(new TimeOnly(12, 0)), TimeSpan.FromHours(-3)).ToUniversalTime(); // noon in Brasília, stored as UTC
            db.Add(StatusChange.ForMatter(matter.Id, StatusChangeKind.Closed, reason ?? "Closed in the legacy system", Actor, at));
        }
        if (timeBlocked)
        {
            db.Add(StatusChange.ForMatter(matter.Id, StatusChangeKind.TimeEntriesBlocked, "Blocked in the legacy system", Actor, now));
        }

        if (expensesBlocked)
        {
            db.Add(StatusChange.ForMatter(matter.Id, StatusChangeKind.ExpensesBlocked, "Blocked in the legacy system", Actor, now));
        }
    }

    /// <summary>New Clients and Matters continue after the highest legacy numbers (ADR-0017).</summary>
    private async Task AdvanceCountersAsync(IEnumerable<Client> clients, CancellationToken ct)
    {
        var all = clients.ToList();
        await db.SetCounterAtLeastAsync("client", all.Select(c => Leading(c.Code)).DefaultIfEmpty(0).Max(), ct);
        // Per Client, the greatest number among its longest ones ("15" > "9"): one grouped read, a few rows per Client,
        // never every number in memory.
        var highest = (await db.Matters.Where(m => m.LegacySource == MatterSource && m.Number.Length <= 18)
                .GroupBy(m => new { m.ClientId, m.Number.Length })
                .Select(g => new { g.Key.ClientId, g.Key.Length, Max = g.Max(m => m.Number) }).ToListAsync(ct))
            .GroupBy(r => r.ClientId)
            .Select(g => (ClientId: g.Key, Value: g.Select(r => Leading(r.Max ?? "")).Max()))
            .ToList();
        foreach (var (clientId, value) in highest)
        {
            await db.SetCounterAtLeastAsync($"matter:{clientId}", value, ct);
        }

        // Numbering for the whole firm continues after the highest number of any Client (ADR-0049 §6); harmless otherwise.
        await db.SetCounterAtLeastAsync("matter", highest.Select(h => h.Value).DefaultIfEmpty(0).Max(), ct);
    }

    /// <summary>FNV-1a, 64 bits: a stable hash of a code key (string.GetHashCode is 32 bits and changes per process).</summary>
    private static ulong KeyHash(string key)
    {
        var hash = 14695981039346656037UL;
        foreach (var c in key)
        {
            hash = (hash ^ c) * 1099511628211UL;
        }

        return hash;
    }

    private static long Leading(string code) =>
        long.TryParse(new string(code.TakeWhile(char.IsAsciiDigit).ToArray()), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;

    private async Task TotalsAsync(PreloadContext context, CancellationToken ct)
    {
        if (context.DryRun)
        {
            return;
        }

        var clients = context.Report.For("client").Totals;
        foreach (var g in await db.Clients.Where(c => c.LegacySource == ClientSource).GroupBy(c => c.Status).Select(g => new { g.Key, Count = g.LongCount() }).ToListAsync(ct))
        {
            clients[$"status:{g.Key}"] = g.Count;
        }

        clients["confidential"] = await db.Clients.LongCountAsync(c => c.LegacySource == ClientSource && c.Confidential, ct);
        var matters = context.Report.For("matter").Totals;
        foreach (var g in await db.Matters.Where(m => m.LegacySource == MatterSource).GroupBy(m => m.Status).Select(g => new { g.Key, Count = g.LongCount() }).ToListAsync(ct))
        {
            matters[$"status:{g.Key}"] = g.Count;
        }

        matters["confidential"] = await db.Matters.LongCountAsync(m => m.LegacySource == MatterSource && m.Confidential, ct);
        matters["timeEntriesBlocked"] = await db.Matters.LongCountAsync(m => m.LegacySource == MatterSource && m.TimeEntriesBlocked, ct);
    }

    private static async Task<List<Row>> ReadAsync(PreloadContext context, string sql, CancellationToken ct)
    {
        var rows = new List<Row>();
        await foreach (var row in context.Source.QueryAsync(sql, ct))
        {
            rows.Add(new Row(row));
        }

        return rows;
    }

    /// <summary>A legacy row with typed accessors; blank strings read as null.</summary>
    private sealed record Row(IReadOnlyDictionary<string, object?> Values)
    {
        public string? Text(string column) =>
            Values.GetValueOrDefault(column) is { } v && Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } s ? s : null;

        public long Number(string column) => Values.GetValueOrDefault(column) is { } v ? Convert.ToInt64(v, CultureInfo.InvariantCulture) : 0;

        public DateOnly? Date(string column) =>
            Text(column) is { } s ? DateOnly.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
    }
}
