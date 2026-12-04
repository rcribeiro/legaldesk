using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Localities.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>Clients and the Persons behind them (docs/specs/clients-and-matters.md, ADR-0024).</summary>
internal sealed class ClientService(
    LegalDbContext db, IRecordValidator records, LegalClock clock, IDataIssues dataIssues, ILocalities localities, IEnumerable<IPersonRoleReferences> roles,
    RecordReferences references, IProfessionalDirectory professionals,
    MatterNumbering numbering, LegalDesk.Platform.Configuration.Contracts.ITenantSettings settings)
{
    /// <summary>The fields the Clients list may be sorted and filtered by (docs/ux/list-parity.md).</summary>
    public static readonly ListFields<Client> Fields = new ListFields<Client>()
        .Code("code", c => c.Code)
        .Text("name", c => c.Person.Name, key: c => c.Person.NameSearch)
        .Text("tradeName", c => c.Person.TradeName, key: c => c.Person.TradeNameSearch)
        .Text("taxId", c => c.Person.TaxId)
        .Text("email", c => c.Person.Email, sortable: false) // the main e-mail (ADR-0035)
        .Text("phone", c => c.Person.PhoneDigits, sortable: false) // the main phone's digits (indexed), see PhoneFilterDigits
        .Enum("kind", c => c.Person.Kind)
        .Enum("stage", c => c.Stage)
        .Enum("status", c => c.Status)
        .Date("openedOn", c => c.OpenedOn)
        .Date("closedOn", c => c.ClosedOn)
        .Boolean("confidential", c => c.Confidential)
        .Boolean("acceptsNewMatters", c => c.AcceptsNewMatters)
        .Number("openIssues", c => c.OpenDataIssues + c.Person.OpenDataIssues)
        .Reference("responsiblePartnerId", c => c.ResponsiblePartnerId) // no sort by a Professional's name (ADR-0051 §5)
        .Reference("clientGroupId", c => c.ClientGroupId, sortKey: c => c.ClientGroup!.NameSearch)
        .ThenBy(c => c.Id)
        .SortByDefault("name,code");

    /// <summary>
    /// The phone filter compares digits only, so "(11) 98765" finds "11987654321": the typed value keeps its digits before the
    /// list parses it (docs/specs/person-contacts-and-names.md, Volumes and performance).
    /// </summary>
    public static string[]? PhoneFilterDigits(string[]? filters) => filters?.Select(f =>
        f.StartsWith("phone:", StringComparison.Ordinal) && f.Split(':', 3) is [_, var op, var value] ? $"phone:{op}:{ContactText.Digits(value)}" : f).ToArray();

    /// <summary>A phone filter whose value has no digit can match nothing: refused with its own problem rather than an empty list.</summary>
    public static ListProblem? PhoneFilterWithoutDigits(string[]? filters) => filters?
        .Where(f => f.StartsWith("phone:", StringComparison.Ordinal) && f.Split(':', 3) is [_, _, var value] && ContactText.Digits(value).Length == 0)
        .Select(f => new ListProblem("f", "phone-filter-no-digits", "Type at least one digit of the phone number."))
        .FirstOrDefault();

    /// <summary>A list request that filters or sorts by tax ID from a User who doesn't see CPFs: refused (it would reveal them).</summary>
    public static IReadOnlyList<ListProblem> TaxIdFieldProblems(ListCriteria<Client> criteria, bool fullTaxIds) =>
        fullTaxIds || !criteria.Sort.Any(k => k.Field.Name == "taxId") && !criteria.Conditions.Any(c => c.Field.Name == "taxId")
            ? []
            : [new("taxId", "field-not-permitted", "Your profile doesn't show full CPFs, so the list can't be filtered or sorted by tax ID.")];

    public async Task<ClientPage> ListAsync(ClientQuery q, ListCriteria<Client> criteria, CancellationToken ct)
    {
        var pageSize = Math.Clamp(q.PageSize, 1, 100);
        var query = Filtered(q, criteria);

        // Counts per status for the status tabs, with every other filter applied (docs/ux/reference-patterns.md); only when asked
        // (the first page): the next pages keep the first page's, so a page costs no full pass of the filtered set (ADR-0048).
        var counts = q.Count
            ? await query.GroupBy(c => c.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct)
            : null;
        if (q.Status is { } status)
        {
            query = query.Where(c => c.Status == status);
        }
        int? total = q.Count ? await query.CountAsync(ct) : null;
        // Keyset pages in the order asked for, never OFFSET (ADR-0048): the rows after the previous page's last one.
        var keyset = await criteria.PageAsync(query, db.Database, ToListItem, q.After, pageSize, ct);
        var items = keyset.Items;
        // The Responsible Partners' names, one directory call per page (ADR-0051 §5).
        var people = await professionals.GetAsync(items.Select(i => i.ResponsiblePartnerId).OfType<Guid>().ToList(), clock.Today, ct);
        items = items.Select(i => i with
        {
            ResponsiblePartner = ProfessionalRef.Of(i.ResponsiblePartnerId, people),
            TaxId = q.FullTaxIds ? i.TaxId : TaxId.MaskCpf(i.TaxId), // persons.view-tax-ids (LGPD); a CNPJ is never masked
        }).ToList();
        return new ClientPage(items, total, keyset.Next, pageSize, counts is null ? null : StatusCounts.From(counts));
    }

    /// <summary>
    /// Every Client the list shows with these filters, in its order, as a CSV export. A CPF (an individual's tax ID) is masked
    /// unless <paramref name="fullTaxIds"/> (Permission <c>clients.export-tax-ids</c>, LGPD); a CNPJ is public company data. The
    /// main e-mail, phone and Social Profile are columns only with <paramref name="contacts"/> (<c>clients.export-contacts</c>,
    /// ADR-0035): without it the file has no contact columns at all.
    /// </summary>
    public async Task<ListExport> ExportAsync(ClientQuery q, ListCriteria<Client> criteria, bool fullTaxIds, CancellationToken ct, bool contacts = false)
    {
        var query = Filtered(q, criteria);
        if (q.Status is { } status)
        {
            query = query.Where(c => c.Status == status);
        }
        // The Responsible Partners of the whole export: at most one per Professional (docs/specs/pilot-fields.md §4).
        var partnerIds = await query.Where(c => c.ResponsiblePartnerId != null).Select(c => c.ResponsiblePartnerId!.Value).Distinct().ToListAsync(ct);
        var people = await professionals.GetAsync(partnerIds, clock.Today, ct);
        var projection = contacts ? ToExportRowWithContacts : ToExportRow;
        List<(string, Func<ClientExportRow, object?>)> columns = [
            ("code", r => r.Item.Code), ("name", r => r.Item.Name), ("trade_name", r => r.Item.TradeName),
            ("tax_id", r => fullTaxIds ? r.Item.TaxId : TaxId.MaskCpf(r.Item.TaxId)),
            ("stage", r => r.Item.Stage), ("status", r => r.Item.Status), ("opened_on", r => r.Item.OpenedOn),
            ("open_issues", r => r.Item.OpenIssues),
            ("responsible_partner_initials", r => ProfessionalRef.Of(r.Item.ResponsiblePartnerId, people)?.Initials),
            ("responsible_partner", r => ProfessionalRef.Of(r.Item.ResponsiblePartnerId, people)?.Name),
            ("client_group_code", r => r.Item.ClientGroup?.Code), ("client_group", r => r.Item.ClientGroup?.Name)];
        if (contacts)
        {
            columns.AddRange([("email", r => r.Email), ("phone", r => r.Phone), ("social_profile", r => r.SocialProfile)]);
        }

        return ListExport.Of(await query.CountAsync(ct), () => ListSnapshot.ReadAsync(db.Database, () => criteria.Order(query, db.Database).Select(projection).AsAsyncEnumerable(), ct), columns);
    }

    private static readonly System.Linq.Expressions.Expression<Func<Client, ClientExportRow>> ToExportRow = c => new ClientExportRow(new ClientListItem(
        c.Id, c.Code, c.PersonId, c.Person.Name, c.Person.TradeName, c.Person.TaxId, c.Stage, c.Status, c.OpenedOn, c.OpenDataIssues + c.Person.OpenDataIssues,
        c.ResponsiblePartnerId, null,
        c.ClientGroup == null ? null : new EntryRef(c.ClientGroup.Id, c.ClientGroup.Code, c.ClientGroup.Name, c.ClientGroup.NameEn, c.ClientGroup.NameEs)),
        null, null, null);

    /// <summary>With the main e-mail and phone (kept on the Person) and the main Social Profile's handle (one indexed lookup per row).</summary>
    private static readonly System.Linq.Expressions.Expression<Func<Client, ClientExportRow>> ToExportRowWithContacts = c => new ClientExportRow(new ClientListItem(
        c.Id, c.Code, c.PersonId, c.Person.Name, c.Person.TradeName, c.Person.TaxId, c.Stage, c.Status, c.OpenedOn, c.OpenDataIssues + c.Person.OpenDataIssues,
        c.ResponsiblePartnerId, null,
        c.ClientGroup == null ? null : new EntryRef(c.ClientGroup.Id, c.ClientGroup.Code, c.ClientGroup.Name, c.ClientGroup.NameEn, c.ClientGroup.NameEs)),
        c.Person.Email, c.Person.Phone,
        c.Person.SocialProfiles.Where(p => p.Main && p.ArchivedAt == null).Select(p => p.Handle).FirstOrDefault());

    private static readonly System.Linq.Expressions.Expression<Func<Client, ClientListItem>> ToListItem = c => new ClientListItem(
        c.Id, c.Code, c.PersonId, c.Person.Name, c.Person.TradeName, c.Person.TaxId, c.Stage, c.Status, c.OpenedOn, c.OpenDataIssues + c.Person.OpenDataIssues,
        c.ResponsiblePartnerId, null,
        c.ClientGroup == null ? null : new EntryRef(c.ClientGroup.Id, c.ClientGroup.Code, c.ClientGroup.Name, c.ClientGroup.NameEn, c.ClientGroup.NameEs));

    /// <summary>The list's filters, except the status (the status tabs count across it).</summary>
    private IQueryable<Client> Filtered(ClientQuery q, ListCriteria<Client> criteria)
    {
        var query = db.Clients.AsNoTracking().Include(c => c.Person).AsQueryable();
        if (q.Stage is { } stage)
        {
            query = query.Where(c => c.Stage == stage);
        }
        if (q.Kind is { } kind)
        {
            query = query.Where(c => c.Person.Kind == kind);
        }
        if (q.WithIssues is { } withIssues)
        {
            query = query.Where(c => (c.OpenDataIssues + c.Person.OpenDataIssues > 0) == withIssues); // Data Issues, ADR-0028
        }
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var pattern = $"%{q.Search.Trim().ToUpperInvariant()}%"; // upper-case LIKE works on PostgreSQL and Oracle (ADR-0026)
            var taxId = TaxId.Normalize(q.Search);
            query = query.Where(c => EF.Functions.Like(c.Code.ToUpper(), pattern) || EF.Functions.Like(c.Person.Name.ToUpper(), pattern)
                || (c.Person.TradeName != null && EF.Functions.Like(c.Person.TradeName.ToUpper(), pattern))
                || (taxId.Length >= 3 && c.Person.TaxId != null && c.Person.TaxId.StartsWith(taxId) && (q.FullTaxIds || c.Person.Kind != PersonKind.Individual)));
        }

        return criteria.Filter(query);
    }

    public async Task<Client?> GetAsync(Guid id, CancellationToken ct) =>
        await db.Clients.AsNoTracking().Include(c => c.Person).AsSplitQuery().FirstOrDefaultAsync(c => c.Id == id, ct);

    /// <summary>A Client Group as a Client shows it.</summary>
    public async Task<EntryRef?> ClientGroupAsync(Guid id, CancellationToken ct) =>
        await db.ClientGroups.AsNoTracking().Where(g => g.Id == id).Select(g => new EntryRef(g.Id, g.Code, g.Name, g.NameEn, g.NameEs)).FirstOrDefaultAsync(ct);

    /// <summary>The Client's Responsible Partner, as screens show it (null when none or not found).</summary>
    public async Task<ProfessionalRef?> ResponsiblePartnerAsync(Client client, CancellationToken ct) =>
        client.ResponsiblePartnerId is { } id ? ProfessionalRef.Of(id, await professionals.GetAsync([id], clock.Today, ct)) : null;

    public async Task<Outcome<Client>> CreateAsync(CreateClient command, Actor actor, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        Person? person;
        if (command.PersonId is { } personId)
        {
            person = await db.Persons.AsSplitQuery().FirstOrDefaultAsync(p => p.Id == personId && p.MergedIntoId == null, ct);
            if (person is null)
            {
                return Outcome<Client>.Invalid("personId", "not-found", "This Person does not exist.");
            }

            // A Client needs its CPF/CNPJ (a Person created as an Invoice Contact may have none); a migrated Person without one
            // keeps its Data Issue instead (ADR-0028), and a Foreign Person has none by definition.
            if (person.TaxId is null && person.Kind != PersonKind.Foreign && person.LegacyId is null)
            {
                return Outcome<Client>.Invalid("personId", "tax-id-required",
                    person.Kind == PersonKind.Company ? "This Person has no CNPJ: add it before making it a Client." : "This Person has no CPF: add it before making it a Client.");
            }
        }
        else if (command.Person is { } data)
        {
            problems.AddRange(PersonValidator.Validate(data));
            problems.AddRange(await AddressRules.CheckMunicipalitiesAsync(localities, data, [], "person", ct));
            if (problems.Count == 0 && await TaxIdTakenAsync(data, exceptPersonId: null, actor.FullTaxIds, ct) is { } taken)
            {
                problems.Add(taken);
            }

            person = problems.Count == 0 ? Person.Create(data, actor.Login, clock.Now) : null;
        }
        else
        {
            return Outcome<Client>.Invalid("person", "required", "Send the Person's data, or the id of an existing Person.");
        }

        var clientData = command.Data with { CustomFields = command.Data.CustomFields ?? [] };
        problems.AddRange(ValidateDates(clientData.OpenedOn, closedOn: null));
        problems.AddRange(await CheckReferencesAsync(clientData, saved: null, ct));
        if (person is not null)
        {
            problems.AddRange(await ValidateRecordAsync(person, clientData, code: "", OpenStatus.Open, closedOn: null, actor, ct));
        }

        if (problems.Count > 0)
        {
            return Outcome<Client>.Invalid(problems);
        }

        // The code under the counter's row lock, held until the Client is saved (ADR-0049); typed codes when the firm allows them.
        var policy = await NumberingPolicy.ReadAsync(settings, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var (code, problem) = await numbering.ClientCodeAsync(command.Code, policy, ct);
        if (problem is not null)
        {
            return Outcome<Client>.Invalid(problem.Path, problem.Code, problem.Message);
        }

        if (db.Entry(person!).State == EntityState.Detached)
        {
            db.Persons.Add(person!);
        }

        var client = Client.Create(code!, person!, clientData, actor.Login, clock.Now);
        db.Clients.Add(client);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (LegalDesk.Platform.Tenancy.Contracts.DbErrors.UniqueIndexOf(e) is { } index
            && index.Contains("CLIENT_CODE", StringComparison.Ordinal))
        {
            return Outcome<Client>.Invalid("code", "client-code-taken", "Another Client took this code a moment ago.");
        }

        try
        {
            await transaction.CommitAsync(ct);
        }
        catch (Exception e) when (OneMainContactPoint.Refused(e))
        {
            return Outcome<Client>.Conflict(); // the database's one-main guard (deferred to the commit)
        }
        return Outcome<Client>.Ok(client);
    }

    public async Task<Outcome<Client>> UpdateAsync(Guid id, UpdateClient command, Actor actor, CancellationToken ct)
    {
        var client = await db.Clients.Include(c => c.Person).AsSplitQuery().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (client is null)
        {
            return Outcome<Client>.Missing();
        }

        // A CPF sent back as the masked value the User was shown (no persons.view-tax-ids) keeps the stored one: the form round-trips
        // what it read without revealing or erasing it (ADR-0036 §11).
        if (command.Person.TaxId is { } sent && client.Person.TaxId is { } stored && sent != stored && sent == TaxId.MaskCpf(stored))
        {
            command = command with { Person = command.Person with { TaxId = stored } };
        }

        // Reference fields left out of the request keep their saved values (docs/specs/pilot-fields.md §2, API).
        command = command with
        {
            Data = command.Data with
            {
                ResponsiblePartnerId = command.Keep?.Contains("responsiblePartnerId") == true ? client.ResponsiblePartnerId : command.Data.ResponsiblePartnerId,
                ClientGroupId = command.Keep?.Contains("clientGroupId") == true ? client.ClientGroupId : command.Data.ClientGroupId,
            },
        };

        if (client.Version != command.Version || client.Person.Version != command.PersonVersion)
        {
            return Outcome<Client>.Conflict();
        }

        // A tax ID another Person has is refused only when it is new or changed: a migrated duplicate stays editable until it
        // is merged (ADR-0028).
        var previousTaxId = client.Person.TaxId;
        var problems = PersonValidator.Validate(command.Person, needsMunicipality: AddressRules.NeedsMunicipality(client.Person.Addresses), saved: client.Person);
        problems.AddRange(await AddressRules.CheckMunicipalitiesAsync(localities, command.Person, client.Person.Addresses, "person", ct));
        if (problems.Count == 0 && NormalizedOrNull(command.Person.TaxId) != previousTaxId
            && await TaxIdTakenAsync(command.Person, client.PersonId, actor.FullTaxIds, ct) is { } taken)
        {
            problems.Add(taken);
        }

        problems.AddRange(ValidateDates(command.Data.OpenedOn, client.ClosedOn));
        problems.AddRange(await CheckReferencesAsync(command.Data, client, ct));
        if (problems.Count == 0 && await AddressInUseAsync(client.Person, command.Person, ct) is { } inUse)
        {
            problems.Add(inUse);
        }
        if (problems.Count == 0)
        {
            // Validate against the record as it will be, with the edited identity.
            var preview = Person.Create(command.Person, actor.Login, clock.Now);
            problems.AddRange(await ValidateRecordAsync(preview, command.Data, client.Code, client.Status, client.ClosedOn, actor, ct));
        }
        if (problems.Count > 0)
        {
            return Outcome<Client>.Invalid(problems);
        }

        client.Person.Update(command.Person, actor.Login, clock.Now);
        client.Update(command.Data, actor.Login, clock.Now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<Client>.Conflict();
        }
        catch (Exception e) when (OneMainContactPoint.Refused(e))
        {
            return Outcome<Client>.Conflict(); // another writer changed the Person's main e-mail, phone or profile meanwhile
        }
        await LegalDataIssues.ResolveAfterPersonSaveAsync(dataIssues, db, client.Person, previousTaxId, actor.Login, ct);
        // The open date, the Client Group and the Responsible Partner were saved as the User sees them.
        await dataIssues.ResolveAsync(LegalDataIssues.Client, client.Id,
            [LegalDataIssues.OpenDateInferred, LegalDataIssues.ClientGroupNotFound, LegalDataIssues.ResponsiblePartnerNotFound], actor.Login, ct);
        return Outcome<Client>.Ok(client);
    }

    public async Task<Outcome<Client>> CloseAsync(Guid id, string? reason, DateOnly? closedOn, Actor actor, CancellationToken ct)
    {
        var client = await db.Clients.Include(c => c.Person).AsSplitQuery().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (client is null)
        {
            return Outcome<Client>.Missing();
        }

        var on = closedOn ?? clock.Today;
        var problems = ValidateDates(client.OpenedOn, on);
        var openMatters = await db.Matters.CountAsync(m => m.ClientId == id && m.Status == OpenStatus.Open, ct);
        if (openMatters > 0)
        {
            problems.Add(new("status", "open-matters", $"The Client still has {openMatters} open Matter(s); close them first."));
        }

        if (problems.Count > 0)
        {
            return Outcome<Client>.Invalid(problems);
        }

        return await ChangeAsync(client, () => client.Close(on, reason ?? "", actor.Login, clock.Now), actor.Login, ct);
    }

    public async Task<Outcome<Client>> ReopenAsync(Guid id, string? reason, Actor actor, CancellationToken ct)
    {
        var client = await db.Clients.Include(c => c.Person).AsSplitQuery().FirstOrDefaultAsync(c => c.Id == id, ct);
        return client is null ? Outcome<Client>.Missing() : await ChangeAsync(client, () => client.Reopen(reason ?? "", actor.Login, clock.Now), actor.Login, ct);
    }

    public async Task<IReadOnlyList<StatusChange>> HistoryAsync(Guid id, CancellationToken ct) =>
        await db.ClientStatusChanges.AsNoTracking().Where(s => s.EntityId == id).OrderByDescending(s => s.ChangedAt).ToListAsync(ct);

    public async Task<IReadOnlyList<Person>> FindPersonsAsync(string taxId, CancellationToken ct)
    {
        var normalized = TaxId.Normalize(taxId);
        return await db.Persons.AsNoTracking().Where(p => p.TaxId == normalized && p.MergedIntoId == null).ToListAsync(ct);
    }

    private async Task<Outcome<Client>> ChangeAsync(Client client, Func<StatusChange> change, string user, CancellationToken ct)
    {
        try
        {
            db.Add(change());
        }
        catch (DomainException e)
        {
            return Outcome<Client>.Invalid(e.Code == "reason-required" ? "reason" : "status", e.Code, e.Message);
        }
        await db.SaveChangesAsync(ct);
        // Closing or reopening sets the status explicitly, so an inferred close date no longer stands.
        await LegalDataIssues.ResolveAfterStatusChangeAsync(dataIssues, LegalDataIssues.Client, client.Id, user, ct);
        return Outcome<Client>.Ok(client);
    }

    /// <summary>An address a Payor bills to cannot be removed; say which Billing Arrangement uses it (ADR-0045 §4).</summary>
    private async Task<FieldProblem?> AddressInUseAsync(Person person, PersonData edited, CancellationToken ct)
    {
        // Removing an address archives it (ADR-0035 §3); one a Payor bills to stays refused until roles fall back (slice 3).
        var kept = (edited.Addresses ?? []).Where(a => !a.Archived).Select(a => a.Id).OfType<Guid>().ToHashSet();
        var removed = person.Addresses.Where(a => a.ArchivedAt is null && !kept.Contains(a.Id)).Select(a => a.Id).ToList();
        if (removed.Count == 0)
        {
            return null;
        }

        foreach (var role in roles)
        {
            if (await role.DescribeAddressUseAsync(person.Id, removed, ct) is { } use)
            {
                return new FieldProblem("person.addresses[0].street", "address-in-use", use);
            }
        }

        return null;
    }

    private static string? NormalizedOrNull(string? taxId) => string.IsNullOrWhiteSpace(taxId) ? null : TaxId.Normalize(taxId);

    private async Task<FieldProblem?> TaxIdTakenAsync(PersonData data, Guid? exceptPersonId, bool fullTaxIds, CancellationToken ct)
    {
        if (data.Kind == PersonKind.Foreign || string.IsNullOrWhiteSpace(data.TaxId))
        {
            return null;
        }

        var normalized = TaxId.Normalize(data.TaxId);
        var other = await db.Persons.AsNoTracking().Where(p => p.TaxId == normalized && p.Id != exceptPersonId && p.MergedIntoId == null).Select(p => new { p.Id, p.Name }).FirstOrDefaultAsync(ct);
        // Without persons.view-tax-ids the answer doesn't say whose CPF it is (a CPF oracle otherwise; a CNPJ is public).
        return other is null ? null
            : fullTaxIds || TaxId.MaskCpf(normalized) == normalized
                ? new FieldProblem("person.taxId", "duplicate-tax-id", $"This tax ID is already registered for {other.Name} ({other.Id}). Use that Person to add a branch Client.")
                : new FieldProblem("person.taxId", "duplicate-tax-id", "This CPF is already registered for another Person.");
    }

    /// <summary>The Responsible Partner and Client Group, when new or changed (docs/specs/pilot-fields.md §2).</summary>
    private Task<List<FieldProblem>> CheckReferencesAsync(ClientData data, Client? saved, CancellationToken ct) => references.CheckAsync(
        [new("responsiblePartnerId", data.ResponsiblePartnerId, saved?.ResponsiblePartnerId, Responsible: true)],
        [new("clientGroupId", ReferenceList.ClientGroup, data.ClientGroupId, saved?.ClientGroupId)],
        ct);

    private List<FieldProblem> ValidateDates(DateOnly openedOn, DateOnly? closedOn)
    {
        var problems = new List<FieldProblem>();
        if (openedOn > clock.Today)
        {
            problems.Add(new("openedOn", "future-date", "The open date cannot be in the future."));
        }

        if (closedOn is { } c && c > clock.Today)
        {
            problems.Add(new("closedOn", "future-date", "The close date cannot be in the future."));
        }

        if (closedOn is { } d && d < openedOn)
        {
            problems.Add(new("closedOn", "before-open-date", "The close date cannot be before the open date."));
        }

        return problems;
    }

    /// <summary>Custom Fields and Layout-required fields, through the Configuration module (ADR-0019).</summary>
    private async Task<IEnumerable<FieldProblem>> ValidateRecordAsync(
        Person person, ClientData data, string code, OpenStatus status, DateOnly? closedOn, Actor actor, CancellationToken ct)
    {
        var record = new Dictionary<string, object?>
        {
            ["code"] = code,
            ["kind"] = person.Kind.ToString(),
            ["name"] = person.Name,
            ["tradeName"] = person.TradeName,
            ["taxId"] = person.TaxId,
            ["stateRegistration"] = person.StateRegistration,
            ["municipalRegistration"] = person.MunicipalRegistration,
            ["email"] = person.Email,
            ["phone"] = person.Phone,
            ["socialProfiles"] = person.SocialProfiles.FirstOrDefault(p => p.Main && p.ArchivedAt is null)?.Handle,
            ["stage"] = data.Stage.ToString(),
            ["status"] = status.ToString(),
            ["openedOn"] = data.OpenedOn,
            ["closedOn"] = closedOn,
            ["acceptsNewMatters"] = data.AcceptsNewMatters,
            ["confidential"] = data.Confidential,
            ["notes"] = data.Notes,
            ["responsiblePartnerId"] = data.ResponsiblePartnerId?.ToString(),
            ["clientGroupId"] = data.ClientGroupId?.ToString(),
            ["custom"] = JsonPlain.ToDictionary(data.CustomFields),
        };
        var problems = await records.ValidateAsync(ClientEntity.EntityName, record, actor.ToLayoutUser(), clock.Today, ct);
        return problems.Select(p => new FieldProblem(p.Path, p.Code, p.Message));
    }
}

public sealed record CreateClient(PersonData? Person, Guid? PersonId, ClientData Data, string? Code = null);

/// <param name="Keep">Reference fields the request left out: they keep their saved values.</param>
public sealed record UpdateClient(int Version, int PersonVersion, PersonData Person, ClientData Data, IReadOnlySet<string>? Keep = null);

public sealed record ClientListItem(
    Guid Id, string Code, Guid PersonId, string Name, string? TradeName, string? TaxId, ClientStage Stage, OpenStatus Status, DateOnly OpenedOn, int OpenIssues,
    [property: System.Text.Json.Serialization.JsonIgnore] Guid? ResponsiblePartnerId, ProfessionalRef? ResponsiblePartner, EntryRef? ClientGroup);

/// <summary>A Reference List entry as a record shows it (e.g. a Client's Client Group): the screens pick the name by language.</summary>
public sealed record EntryRef(Guid Id, string? Code, string Name, string? NameEn, string? NameEs);

/// <summary>A Professional as a Client or Matter shows it, read through <see cref="IProfessionalDirectory"/> (ADR-0051).</summary>
public sealed record ProfessionalRef(Guid Id, string Initials, string Name)
{
    /// <summary>The Professional <paramref name="id"/> from a directory answer; a missing one shows its id only.</summary>
    public static ProfessionalRef? Of(Guid? id, IReadOnlyDictionary<Guid, ProfessionalSummary> found) => id is not { } i
        ? null
        : found.TryGetValue(i, out var p) ? new ProfessionalRef(i, p.Initials, p.Name) : new ProfessionalRef(i, "?", "");
}

/// <summary>A row of the Clients export: the list's row and, with <c>clients.export-contacts</c>, the main contacts.</summary>
public sealed record ClientExportRow(ClientListItem Item, string? Email, string? Phone, string? SocialProfile);

/// <summary>
/// A page of the Clients list: <paramref name="Next"/> is the cursor of the next page (<c>after=</c>), null on the last one;
/// <paramref name="Total"/> and <paramref name="Counts"/> only when counted (the first page, or <c>count=true</c>), null otherwise.
/// </summary>
public sealed record ClientPage(IReadOnlyList<ClientListItem> Items, int? Total, string? Next, int PageSize, StatusCounts? Counts);

/// <param name="FullTaxIds">The User sees full CPFs (<c>persons.view-tax-ids</c>): otherwise the list masks them and a search by CPF finds nothing.</param>
public sealed record ClientQuery(string? Search, OpenStatus? Status, ClientStage? Stage, PersonKind? Kind, string? After, int PageSize, bool? WithIssues = null, bool FullTaxIds = false, bool Count = true);

/// <summary>How many rows each status tab holds, given the other filters.</summary>
public sealed record StatusCounts(int Open, int Closed, int All)
{
    public static StatusCounts From(IReadOnlyDictionary<OpenStatus, int> counts)
    {
        var open = counts.GetValueOrDefault(OpenStatus.Open);
        var closed = counts.GetValueOrDefault(OpenStatus.Closed);
        return new StatusCounts(open, closed, open + closed);
    }
}

/// <summary>Who is acting: the signed-in User.</summary>
public sealed record Actor(string Login, IReadOnlyList<string> Roles)
{
    /// <summary>Whether the User sees full CPFs (<c>persons.view-tax-ids</c>, ADR-0036 §11): a duplicate CPF names its holder only then.</summary>
    public bool FullTaxIds { get; init; }

    public LayoutUser ToLayoutUser() => new(Login, Login, Roles);
}

/// <summary>JSON values (Custom Fields) as the plain values Conditions and validators expect.</summary>
internal static class JsonPlain
{
    public static Dictionary<string, object?> ToDictionary(JsonObject? json) =>
        json is null ? [] : json.ToDictionary(p => p.Key, p => ToPlain(p.Value));

    public static object? ToPlain(JsonNode? node) => node switch
    {
        null => null,
        JsonObject o => ToDictionary(o),
        JsonArray a => a.Select(ToPlain).ToList(),
        JsonValue v => v.GetValueKind() switch
        {
            JsonValueKind.String => v.GetValue<string>(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => v.GetValue<double>(),
            _ => null,
        },
        _ => null,
    };
}

/// <summary>Now and today in the Tenant's time zone (Brasília until it becomes a Tenant Setting).</summary>
public sealed class LegalClock(TimeProvider time)
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public DateTimeOffset Now => time.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), Zone).DateTime);
}
