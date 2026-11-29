using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// Persons on their own, for the roles other modules keep (a Professional in Time &amp; Expense, ADR-0033): create one, and
/// edit its identity (name, tax ID, contacts). Addresses are edited with the Client.
/// </summary>
internal sealed class PersonService(LegalDbContext db, LegalClock clock, IDataIssues dataIssues)
{
    /// <summary>Issue codes about the identity fields, which a valid identity save settles (address issues stay open).</summary>
    private static readonly string[] IdentityIssues =
    [
        LegalDataIssues.InvalidTaxId, LegalDataIssues.MissingTaxId, LegalDataIssues.MissingName, LegalDataIssues.InvalidEmail,
        "truncated-name", "truncated-trade-name", "truncated-state-registration", "truncated-municipal-registration", "truncated-phone",
    ];

    public async Task<Person?> GetAsync(Guid id, CancellationToken ct) =>
        await db.Persons.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<Outcome<Person>> CreateAsync(PersonData data, Actor actor, CancellationToken ct)
    {
        var identity = data with { Addresses = null };
        var problems = PersonValidator.Validate(identity);
        if (problems.Count == 0 && await TaxIdTakenAsync(identity, exceptPersonId: null, ct) is { } taken)
        {
            problems.Add(taken);
        }

        if (problems.Count > 0)
        {
            return Outcome<Person>.Invalid(problems);
        }

        var person = Person.Create(identity, actor.Login, clock.Now);
        db.Persons.Add(person);
        await db.SaveChangesAsync(ct);
        return Outcome<Person>.Ok(person);
    }

    public async Task<Outcome<Person>> UpdateIdentityAsync(Guid id, int version, PersonData data, Actor actor, CancellationToken ct)
    {
        var person = await db.Persons.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (person is null || person.MergedIntoId is not null)
        {
            return Outcome<Person>.Missing();
        }

        if (person.Version != version)
        {
            return Outcome<Person>.Conflict();
        }

        var identity = data with { Addresses = null };
        var previousTaxId = person.TaxId;
        var problems = PersonValidator.Validate(identity);
        var newTaxId = identity.Kind == PersonKind.Foreign || string.IsNullOrWhiteSpace(identity.TaxId) ? null : TaxId.Normalize(identity.TaxId);
        if (problems.Count == 0 && newTaxId != previousTaxId && await TaxIdTakenAsync(identity, person.Id, ct) is { } taken)
        {
            problems.Add(taken); // a migrated duplicate stays editable until merged, as long as its tax ID is untouched (ADR-0028)
        }

        if (problems.Count > 0)
        {
            return Outcome<Person>.Invalid(problems);
        }

        person.SetIdentity(identity, actor.Login, clock.Now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<Person>.Conflict();
        }

        await dataIssues.ResolveAsync(LegalDataIssues.Person, person.Id, IdentityIssues, actor.Login, ct);
        foreach (var taxId in new[] { previousTaxId, person.TaxId }.OfType<string>().Distinct(StringComparer.Ordinal))
        {
            var holders = await db.Persons.AsNoTracking().Where(p => p.TaxId == taxId && p.MergedIntoId == null).Select(p => p.Id).Take(2).ToListAsync(ct);
            if (holders.Count == 1)
            {
                await dataIssues.ResolveAsync(LegalDataIssues.Person, holders[0], [LegalDataIssues.PossibleDuplicate], actor.Login, ct);
            }
        }

        return Outcome<Person>.Ok(person);
    }

    private async Task<FieldProblem?> TaxIdTakenAsync(PersonData data, Guid? exceptPersonId, CancellationToken ct)
    {
        if (data.Kind == PersonKind.Foreign || string.IsNullOrWhiteSpace(data.TaxId))
        {
            return null;
        }

        var normalized = TaxId.Normalize(data.TaxId);
        var other = await db.Persons.AsNoTracking().Where(p => p.TaxId == normalized && p.Id != exceptPersonId && p.MergedIntoId == null)
            .Select(p => new { p.Id, p.Name }).FirstOrDefaultAsync(ct);
        return other is null
            ? null
            : new FieldProblem("person.taxId", "duplicate-tax-id", $"This tax ID is already registered for {other.Name} ({other.Id}). Use that Person.");
    }
}

/// <summary>Legal's <see cref="IPersonDirectory"/>: Persons for other modules, read-only.</summary>
internal sealed class PersonDirectory(LegalDbContext db) : IPersonDirectory
{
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

    public async Task<IReadOnlyList<PersonSummary>> SearchAsync(string text, int limit, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var pattern = $"%{text.Trim().ToUpperInvariant()}%"; // upper-case LIKE works on PostgreSQL and Oracle (ADR-0026)
        var taxId = TaxId.Normalize(text);
        var rows = await db.Persons.AsNoTracking()
            .Where(p => p.MergedIntoId == null
                && (EF.Functions.Like(p.Name.ToUpper(), pattern) || (taxId.Length >= 3 && p.TaxId != null && p.TaxId.StartsWith(taxId))))
            .OrderBy(p => p.Name).ThenBy(p => p.Id)
            .Take(Math.Clamp(limit, 1, 50))
            .Select(p => new { p.Id, p.Kind, p.Name, p.TaxId, p.Email, p.MergedIntoId })
            .ToListAsync(ct);
        return rows.Select(p => new PersonSummary(p.Id, p.Kind.ToString(), p.Name, p.TaxId, p.Email, p.MergedIntoId)).ToList();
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
