using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Localities.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// Persons on their own, for the roles other modules keep (a Professional in Time &amp; Expense, ADR-0033): create one, and
/// edit its name, tax ID and e-mail. Every other field (kind, trade name, registrations, phone, addresses) is left as it is:
/// those are edited with the Client. A Client's Person is edited on the Client screen only, where the Client's Layout and
/// Custom Field rules apply (ADR-0019).
/// </summary>
internal sealed class PersonService(LegalDbContext db, LegalClock clock, IDataIssues dataIssues)
{
    public async Task<Person?> GetAsync(Guid id, CancellationToken ct) =>
        await db.Persons.AsNoTracking().AsSplitQuery().FirstOrDefaultAsync(p => p.Id == id, ct);

    /// <summary>A new Person with its identity only: addresses are added on the Client screen if the Person becomes one.</summary>
    public async Task<Outcome<Person>> CreateAsync(PersonData data, Actor actor, CancellationToken ct)
    {
        var identity = data with { Addresses = null };
        var problems = PersonValidator.Validate(identity);
        if (problems.Count == 0 && await TaxIdTakenAsync(identity, exceptPersonId: null, actor.FullTaxIds, ct) is { } taken)
        {
            problems.Add(taken);
        }

        if (problems.Count > 0)
        {
            return Outcome<Person>.Invalid(problems);
        }

        var person = Person.Create(identity, actor.Login, clock.Now);
        db.Persons.Add(person);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (Exception e) when (OneMainContactPoint.Refused(e))
        {
            return Outcome<Person>.Conflict();
        }
        return Outcome<Person>.Ok(person);
    }

    /// <summary>
    /// A Person created on the spot to receive invoices (ADR-0035 §7; person-contacts-and-names.md, "Creating a contact on the
    /// spot"): a name and, optionally, an e-mail and a CPF/CNPJ, which isn't required because the Invoice Contact is not the
    /// taker of the NFS-e (the Payor is). Only Persons without a CPF/CNPJ are reused: one with the same name and e-mail is
    /// returned instead of a duplicate (LegalDesk 12 refuses a second Person without CPF with the same name,
    /// <c>PessoaDuplicada.cs:48-56</c>); with no e-mail, a same-name Person without CPF/CNPJ is reported as a warning.
    /// Two Users creating the same contact at the same instant may both create it (accepted: the Person merge joins them).
    /// </summary>
    public async Task<Outcome<InvoiceContactCreated>> CreateInvoiceContactAsync(InvoiceContactPerson data, Actor actor, CancellationToken ct)
    {
        var kind = data.Kind ?? PersonKind.Individual;
        if (!Enum.IsDefined(kind))
        {
            return Outcome<InvoiceContactCreated>.Invalid("kind", "invalid-kind", "Choose an individual, a company or a foreign person.");
        }

        var email = string.IsNullOrWhiteSpace(data.Email) ? null : data.Email.Trim();
        var identity = new PersonData(kind, data.Name?.Trim() ?? "", TaxId: kind == PersonKind.Foreign ? null : data.TaxId, Email: email);
        var problems = PersonValidator.Validate(identity, taxIdOptional: true);
        if (problems.Count > 0)
        {
            return Outcome<InvoiceContactCreated>.Invalid(problems);
        }

        var warnings = new List<FieldProblem>();
        if (string.IsNullOrWhiteSpace(identity.TaxId))
        {
            // Only Persons without a CPF/CNPJ are candidates, read by the indexed name key; e-mails compared in memory.
            var name = LegalDesk.Platform.Tenancy.Contracts.Lists.ListText.SearchKey(identity.Name);
            var sameName = await db.Persons.AsNoTracking().AsSplitQuery()
                .Where(p => p.MergedIntoId == null && p.TaxId == null && p.Kind == kind && p.NameSearch == name)
                .OrderBy(p => p.CreatedAt).Take(20).ToListAsync(ct);
            if (email is not null && sameName.FirstOrDefault(p => p.Emails.Any(e => e.ArchivedAt == null && e.SameAs(email))) is { } same)
            {
                return Outcome<InvoiceContactCreated>.Ok(InvoiceContactCreated.From(same, created: false, []));
            }

            if (email is null && sameName.Count > 0)
            {
                warnings.Add(new("name", "same-name-exists", "A Person with this name and no CPF/CNPJ already exists: check it isn't the same one."));
            }
        }
        else if (await TaxIdTakenAsync(identity, exceptPersonId: null, actor.FullTaxIds, ct) is { } taken)
        {
            return Outcome<InvoiceContactCreated>.Invalid([taken]);
        }

        var person = Person.Create(identity, actor.Login, clock.Now);
        person.MarkInvoiceContact();
        db.Persons.Add(person);
        await db.SaveChangesAsync(ct);
        return Outcome<InvoiceContactCreated>.Ok(InvoiceContactCreated.From(person, created: true, warnings));
    }

    public async Task<Outcome<Person>> UpdateIdentityAsync(Guid id, IdentityEdit edit, Actor actor, CancellationToken ct)
    {
        var person = await db.Persons.AsSplitQuery().FirstOrDefaultAsync(p => p.Id == id, ct);
        if (person is null || person.MergedIntoId is not null)
        {
            return Outcome<Person>.Missing();
        }

        if (person.Version != edit.Version)
        {
            return Outcome<Person>.Conflict();
        }

        if (await db.Clients.AnyAsync(c => c.PersonId == id, ct))
        {
            return Outcome<Person>.Invalid("person", "person-is-client", "This Person is a Client: edit it on the Client screen, where the Client's rules apply.");
        }

        // Only the edited fields change; the kind, trade name, registrations, phones, Social Profiles and addresses stay as they are.
        // The masked CPF a User without persons.view-tax-ids was shown, sent back, keeps the stored one (ADR-0036 §11).
        var taxId = edit.TaxId is { } sent && person.TaxId is { } stored && sent == TaxId.MaskCpf(stored) ? stored : edit.TaxId;
        var identity = new PersonData(person.Kind, edit.Name ?? "", person.TradeName, taxId, person.StateRegistration, person.MunicipalRegistration,
            edit.Email, person.Phone);
        var previousTaxId = person.TaxId;
        // A Person created as an Invoice Contact stays editable without a CPF/CNPJ; any other Person needs one.
        var problems = PersonValidator.Validate(identity, taxIdOptional: person.CreatedAsInvoiceContact);
        var newTaxId = identity.Kind == PersonKind.Foreign || string.IsNullOrWhiteSpace(identity.TaxId) ? null : TaxId.Normalize(identity.TaxId);
        if (problems.Count == 0 && newTaxId != previousTaxId && await TaxIdTakenAsync(identity, person.Id, actor.FullTaxIds, ct) is { } taken)
        {
            problems.Add(taken); // a migrated duplicate stays editable until merged, as long as its tax ID is untouched (ADR-0028)
        }

        if (problems.Count > 0)
        {
            return Outcome<Person>.Invalid(problems);
        }

        person.SetIdentity(identity, actor.Login, clock.Now);
        person.SetMainEmail(edit.Email, clock.Now); // the e-mail typed here is the Person's main e-mail (ADR-0035 §1)
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<Person>.Conflict();
        }
        catch (Exception e) when (OneMainContactPoint.Refused(e))
        {
            return Outcome<Person>.Conflict();
        }

        await LegalDataIssues.ResolveAfterPersonSaveAsync(dataIssues, db, person, previousTaxId, actor.Login, ct);
        return Outcome<Person>.Ok(person);
    }

    private async Task<FieldProblem?> TaxIdTakenAsync(PersonData data, Guid? exceptPersonId, bool fullTaxIds, CancellationToken ct)
    {
        if (data.Kind == PersonKind.Foreign || string.IsNullOrWhiteSpace(data.TaxId))
        {
            return null;
        }

        var normalized = TaxId.Normalize(data.TaxId);
        var other = await db.Persons.AsNoTracking().Where(p => p.TaxId == normalized && p.Id != exceptPersonId && p.MergedIntoId == null)
            .Select(p => new { p.Id, p.Name }).FirstOrDefaultAsync(ct);
        // Without persons.view-tax-ids the answer doesn't say whose CPF it is (a CPF oracle otherwise; a CNPJ is public).
        return other is null ? null
            : fullTaxIds || TaxId.MaskCpf(normalized) == normalized
                ? new FieldProblem("person.taxId", "duplicate-tax-id", $"This tax ID is already registered for {other.Name} ({other.Id}). Use that Person.")
                : new FieldProblem("person.taxId", "duplicate-tax-id", "This CPF is already registered for another Person.");
    }
}

/// <summary>A Person created to receive invoices: a name, and optionally an e-mail and a CPF/CNPJ (Individual by default).</summary>
public sealed record InvoiceContactPerson(string? Name, string? Email = null, string? TaxId = null, PersonKind? Kind = null);

/// <summary>
/// What the Payor screen needs of a contact Person, never more (LGPD): id, kind, name, a CPF/CNPJ (masked by the endpoint),
/// its active e-mails; whether it was created now, and warnings.
/// </summary>
public sealed record InvoiceContactCreated(
    Guid Id, PersonKind Kind, string Name, string? TaxId, IReadOnlyList<InvoiceContactEmail> Emails, bool Created, IReadOnlyList<FieldProblem> Warnings)
{
    public static InvoiceContactCreated From(Person p, bool created, IReadOnlyList<FieldProblem> warnings) => new(
        p.Id, p.Kind, p.Name, p.TaxId,
        p.Emails.Where(e => e.ArchivedAt is null).OrderByDescending(e => e.Main).ThenBy(e => e.Id).Select(e => new InvoiceContactEmail(e.Id, e.Address, e.Label, e.Main)).ToList(),
        created, warnings);
}

public sealed record InvoiceContactEmail(Guid Id, string Address, string? Label, bool Main);

/// <summary>The identity fields a role's screen edits, and the version they were read at; everything else stays unchanged.</summary>
public sealed record IdentityEdit(int Version, string? Name, string? TaxId, string? Email);

/// <summary>Legal's <see cref="IPersonDirectory"/>: Persons for other modules, read-only.</summary>
internal sealed class PersonDirectory(LegalDbContext db, ILocalities localities) : IPersonDirectory
{
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<PersonAddressSummary>>> AddressesAsync(IReadOnlyCollection<Guid> personIds, CancellationToken ct)
    {
        var persons = new List<Person>();
        foreach (var chunk in personIds.Distinct().Chunk(500)) // Oracle allows at most 1,000 values in an IN list
        {
            persons.AddRange(await db.Persons.AsNoTracking().AsSplitQuery().Where(p => chunk.Contains(p.Id)).ToListAsync(ct));
        }

        var municipalities = await AddressRules.MunicipalitiesOfAsync(localities, persons.SelectMany(p => p.Addresses), ct);
        // Archived addresses are never offered (ADR-0035 §3).
        return persons.ToDictionary(p => p.Id, p => (IReadOnlyList<PersonAddressSummary>)p.ActiveAddresses
            .OrderByDescending(a => a.Main).ThenBy(a => a.Street, StringComparer.Ordinal).ThenBy(a => a.Id)
            .Select(a => new PersonAddressSummary(a.Id, p.Id, Label(a, municipalities), a.Main)).ToList());
    }

    public async Task<IReadOnlyDictionary<Guid, PersonContactPoints>> ContactPointsAsync(IReadOnlyCollection<Guid> personIds, CancellationToken ct)
    {
        var persons = new List<Person>();
        foreach (var chunk in personIds.Distinct().Chunk(500)) // Oracle allows at most 1,000 values in an IN list
        {
            persons.AddRange(await db.Persons.AsNoTracking().AsSplitQuery().Where(p => chunk.Contains(p.Id)).ToListAsync(ct));
        }

        var municipalities = await AddressRules.MunicipalitiesOfAsync(localities, persons.SelectMany(p => p.Addresses), ct);
        static string Labelled(string text, string? label) => string.IsNullOrWhiteSpace(label) ? text : $"{text} ({label})";
        return persons.ToDictionary(p => p.Id, p => new PersonContactPoints(
            p.Id,
            p.Emails.OrderBy(e => e.ArchivedAt is not null).ThenByDescending(e => e.Main).ThenBy(e => e.Address, StringComparer.Ordinal).ThenBy(e => e.Id)
                .Select(e => new ContactPointSummary(e.Id, Labelled(e.Address, e.Label), e.Main, e.ArchivedAt is not null)).ToList(),
            p.Phones.OrderBy(e => e.ArchivedAt is not null).ThenByDescending(e => e.Main).ThenBy(e => e.Number, StringComparer.Ordinal).ThenBy(e => e.Id)
                .Select(e => new ContactPointSummary(e.Id, Labelled(e.Number, e.Label), e.Main, e.ArchivedAt is not null)).ToList(),
            p.Addresses.OrderBy(a => a.ArchivedAt is not null).ThenByDescending(a => a.Main).ThenBy(a => a.Street, StringComparer.Ordinal).ThenBy(a => a.Id)
                .Select(a => new ContactPointSummary(a.Id, Label(a, municipalities), a.Main, a.ArchivedAt is not null)).ToList()));
    }

    /// <summary>"Rua Exemplo, 100, sala 2 – Centro – São Paulo/SP": the parts the address has, on one line.</summary>
    private static string Label(Address a, IReadOnlyDictionary<string, MunicipalityView> municipalities)
    {
        var street = string.Join(", ", new[] { a.Street, a.Number, a.Complement }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var city = a.MunicipalityCode is { } code && municipalities.TryGetValue(code, out var m)
            ? $"{m.Name}/{m.Uf}"
            : string.Join("/", new[] { a.City, a.State }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return string.Join(" – ", new[] { street, a.District, city, a.Country == "BR" ? null : a.Country }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    public async Task<IReadOnlyDictionary<Guid, PersonSummary>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var result = new Dictionary<Guid, PersonSummary>();
        foreach (var chunk in ids.Distinct().Chunk(500)) // Oracle allows at most 1,000 values in an IN list
        {
            foreach (var p in await db.Persons.AsNoTracking().Where(p => chunk.Contains(p.Id))
                .Select(p => new { p.Id, p.Kind, p.Name, p.TaxId, p.Email, p.MergedIntoId }).ToListAsync(ct))
            {
                result[p.Id] = new PersonSummary(p.Id, p.Kind.ToString(), p.Name, p.TaxId, p.Email, p.MergedIntoId);
            }
        }

        return result;
    }

    public async Task<IReadOnlyList<PersonSummary>> SearchAsync(string text, int limit, bool fullTaxIds, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var pattern = $"%{text.Trim().ToUpperInvariant()}%"; // upper-case LIKE works on PostgreSQL and Oracle (ADR-0026)
        var taxId = TaxId.Normalize(text);
        var rows = await db.Persons.AsNoTracking()
            .Where(p => p.MergedIntoId == null
                && (EF.Functions.Like(p.Name.ToUpper(), pattern)
                    || (taxId.Length >= 3 && p.TaxId != null && p.TaxId.StartsWith(taxId) && (fullTaxIds || p.Kind != PersonKind.Individual))))
            .OrderBy(p => p.Name).ThenBy(p => p.Id)
            .Take(Math.Clamp(limit, 1, 50))
            .Select(p => new { p.Id, p.Kind, p.Name, p.TaxId, p.Email, p.MergedIntoId })
            .ToListAsync(ct);
        return rows.Select(p => new PersonSummary(p.Id, p.Kind.ToString(), p.Name, fullTaxIds ? p.TaxId : TaxId.MaskCpf(p.TaxId), p.Email, p.MergedIntoId)).ToList();
    }

    public async Task<IReadOnlyDictionary<string, Guid>> FindByLegacyIdsAsync(string legacySource, IReadOnlyCollection<string> legacyIds, CancellationToken ct)
    {
        var rows = new List<(string LegacyId, Guid Id, Guid? MergedIntoId)>();
        foreach (var chunk in legacyIds.Distinct(StringComparer.Ordinal).Chunk(500))
        {
            rows.AddRange((await db.Persons.AsNoTracking().Where(p => p.LegacySource == legacySource && chunk.Contains(p.LegacyId!))
                .Select(p => new { p.LegacyId, p.Id, p.MergedIntoId }).ToListAsync(ct)).Select(p => (p.LegacyId!, p.Id, p.MergedIntoId)));
        }

        // Follow merges to the surviving Person (a merged Person may itself have been merged later).
        var mergedInto = rows.Where(r => r.MergedIntoId is not null).ToDictionary(r => r.Id, r => r.MergedIntoId!.Value);
        var pending = mergedInto.Values.Where(id => !mergedInto.ContainsKey(id)).Distinct().ToList();
        while (pending.Count > 0)
        {
            var next = await db.Persons.AsNoTracking().Where(p => pending.Contains(p.Id) && p.MergedIntoId != null)
                .Select(p => new { p.Id, p.MergedIntoId }).ToListAsync(ct);
            foreach (var p in next)
            {
                mergedInto[p.Id] = p.MergedIntoId!.Value;
            }

            pending = next.Select(p => p.MergedIntoId!.Value).Where(id => !mergedInto.ContainsKey(id)).Distinct().ToList();
        }

        Guid Survivor(Guid id)
        {
            for (var hops = 0; mergedInto.TryGetValue(id, out var kept) && hops < 100; hops++)
            {
                id = kept;
            }

            return id;
        }

        return rows.ToDictionary(r => r.LegacyId, r => Survivor(r.Id), StringComparer.Ordinal);
    }
}

/// <summary>Legal's <see cref="IMatterDirectory"/>: Matters for other modules, read-only (ADR-0031 §4).</summary>
internal sealed class MatterDirectory(LegalDbContext db) : IMatterDirectory
{
    public async Task<IReadOnlyList<Guid>> AllIdsAsync(CancellationToken ct) =>
        await db.Matters.AsNoTracking().Select(m => m.Id).ToListAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, MatterSummary>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var result = new Dictionary<Guid, MatterSummary>();
        foreach (var chunk in ids.Distinct().Chunk(500)) // Oracle allows at most 1,000 values in an IN list
        {
            foreach (var m in await db.Matters.AsNoTracking().Where(m => chunk.Contains(m.Id))
                .Select(m => new { m.Id, m.Number, m.Title, m.ClientId, ClientCode = m.Client.Code, ClientName = m.Client.Person.Name, m.Status, m.ClosedOn, m.TimeEntriesBlocked, m.Active, m.OpenedOn, m.Code, m.ParentMatterId, m.OfficeId, m.LegacyId, m.ResponsiblePartnerId })
                .ToListAsync(ct))
            {
                result[m.Id] = new MatterSummary(m.Id, m.Number, m.Title, m.ClientId, m.ClientCode, m.ClientName, m.Status == OpenStatus.Closed, m.ClosedOn,
                    m.TimeEntriesBlocked, m.Active, m.OpenedOn, m.Code, m.ParentMatterId, m.OfficeId, m.LegacyId, m.ResponsiblePartnerId);
            }
        }

        return result;
    }

    public async Task<IReadOnlyList<MatterReviewers>> ReviewersAfterAsync(Guid? after, int limit, CancellationToken ct)
    {
        var query = db.Matters.AsNoTracking();
        if (after is { } a)
        {
            query = query.Where(m => m.Id.CompareTo(a) > 0);
        }

        var ids = await query.OrderBy(m => m.Id).Select(m => m.Id).Take(Math.Clamp(limit, 1, 1_000)).ToListAsync(ct);
        var found = await ReviewersAsync(ids, ct);
        return ids.Where(found.ContainsKey).Select(id => found[id]).ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, MatterReviewers>> ReviewersAsync(IReadOnlyCollection<Guid> matterIds, CancellationToken ct)
    {
        var result = new Dictionary<Guid, MatterReviewers>();
        foreach (var chunk in matterIds.Distinct().Chunk(500)) // Oracle allows at most 1,000 values in an IN list
        {
            var others = (await db.MatterReviewers.AsNoTracking().Where(r => chunk.Contains(r.MatterId))
                .OrderBy(r => r.MatterId).ThenBy(r => r.Position).ThenBy(r => r.ProfessionalId) // the stored order (prebill-review.md §3.2)
                .Select(r => new { r.MatterId, r.ProfessionalId }).ToListAsync(ct)).ToLookup(r => r.MatterId, r => r.ProfessionalId);
            foreach (var m in await db.Matters.AsNoTracking().Where(m => chunk.Contains(m.Id))
                .Select(m => new { m.Id, m.Code, m.ClientId, m.ResponsiblePartnerId, m.ReviewerProfessionalId, m.ParentMatterId }).ToListAsync(ct))
            {
                result[m.Id] = new MatterReviewers(
                    m.Id, m.Code, m.ClientId, m.ResponsiblePartnerId, m.ReviewerProfessionalId, others[m.Id].ToList(), m.ParentMatterId);
            }
        }

        return result;
    }

    public async Task<IReadOnlyList<(Guid MatterId, Guid ParentMatterId)>> ParentLinksAfterAsync(Guid? after, int limit, CancellationToken ct)
    {
        var query = db.Matters.AsNoTracking().Where(m => m.ParentMatterId != null);
        if (after is { } a)
        {
            query = query.Where(m => m.Id.CompareTo(a) > 0);
        }

        return (await query.OrderBy(m => m.Id).Take(limit).Select(m => new { m.Id, Parent = m.ParentMatterId!.Value }).ToListAsync(ct))
            .Select(m => (m.Id, m.Parent)).ToList();
    }

    public async Task<IReadOnlyList<Guid>> DescendantsAsync(IReadOnlyCollection<Guid> parentIds, CancellationToken ct)
    {
        // A root that is itself a descendant of another root is returned too (a save can touch a parent and its child at once).
        var all = new List<Guid>();
        var seen = new HashSet<Guid>();
        var level = parentIds.Distinct().ToList();
        while (level.Count > 0)
        {
            var next = new List<Guid>();
            foreach (var chunk in level.Chunk(500)) // Oracle allows at most 1,000 values in an IN list
            {
                next.AddRange(await db.Matters.AsNoTracking().Where(m => m.ParentMatterId != null && chunk.Contains(m.ParentMatterId.Value)).Select(m => m.Id).ToListAsync(ct));
            }

            level = next.Where(seen.Add).ToList(); // never twice (a cycle is refused on save, but never loop on one)
            all.AddRange(level);
        }

        return all;
    }

    public async Task<IReadOnlyList<Guid>> IdsOfClientAsync(Guid clientId, CancellationToken ct) =>
        await db.Matters.AsNoTracking().Where(m => m.ClientId == clientId).Select(m => m.Id).ToListAsync(ct);

    public async Task<IReadOnlyList<Guid>> IdsOfClientsAsync(IReadOnlyCollection<Guid> clientIds, CancellationToken ct)
    {
        var ids = new List<Guid>();
        foreach (var chunk in clientIds.Distinct().Chunk(500)) // Oracle allows at most 1,000 values in an IN list
        {
            ids.AddRange(await db.Matters.AsNoTracking().Where(m => chunk.Contains(m.ClientId)).Select(m => m.Id).ToListAsync(ct));
        }

        return ids;
    }

    public async Task<IReadOnlyDictionary<string, Guid>> FindByLegacyIdsAsync(string legacySource, IReadOnlyCollection<string> legacyIds, CancellationToken ct)
    {
        var result = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var chunk in legacyIds.Distinct(StringComparer.Ordinal).Chunk(500))
        {
            foreach (var m in await db.Matters.AsNoTracking().Where(m => m.LegacySource == legacySource && chunk.Contains(m.LegacyId!))
                .Select(m => new { m.LegacyId, m.Id }).ToListAsync(ct))
            {
                result[m.LegacyId!] = m.Id;
            }
        }

        return result;
    }
}

/// <summary>Legal's <see cref="IClientDirectory"/>: Clients for other modules, read-only (ADR-0031 §4).</summary>
internal sealed class ClientDirectory(LegalDbContext db) : IClientDirectory
{
    public async Task<IReadOnlyDictionary<Guid, ClientSummary>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var result = new Dictionary<Guid, ClientSummary>();
        foreach (var chunk in ids.Distinct().Chunk(500)) // Oracle allows at most 1,000 values in an IN list
        {
            foreach (var c in await db.Clients.AsNoTracking().Where(c => chunk.Contains(c.Id)).Select(c => new { c.Id, c.Code, c.Person.Name, c.PersonId, c.ResponsiblePartnerId }).ToListAsync(ct))
            {
                result[c.Id] = new ClientSummary(c.Id, c.Code, c.Name, c.PersonId, c.ResponsiblePartnerId);
            }
        }

        return result;
    }

    public async Task<IReadOnlyList<ClientSummary>> OfPersonsAsync(IReadOnlyCollection<Guid> personIds, CancellationToken ct)
    {
        var result = new List<ClientSummary>();
        foreach (var chunk in personIds.Distinct().Chunk(500))
        {
            result.AddRange(await db.Clients.AsNoTracking().Where(c => chunk.Contains(c.PersonId))
                .Select(c => new ClientSummary(c.Id, c.Code, c.Person.Name, c.PersonId)).ToListAsync(ct));
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<string, Guid>> FindByLegacyIdsAsync(string legacySource, IReadOnlyCollection<string> legacyIds, CancellationToken ct)
    {
        var result = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var chunk in legacyIds.Distinct(StringComparer.Ordinal).Chunk(500))
        {
            foreach (var c in await db.Clients.AsNoTracking().Where(c => c.LegacySource == legacySource && chunk.Contains(c.LegacyId!))
                .Select(c => new { c.LegacyId, c.Id }).ToListAsync(ct))
            {
                result[c.LegacyId!] = c.Id;
            }
        }

        return result;
    }
}
