using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Localities.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// The Person merge tool (ADR-0028): the Tenant merges duplicate Persons (e.g. rows sharing a CPF/CNPJ in the legacy system)
/// into one, keeping the identity values it chooses. Roles and references move to the kept Person; the merged ones stay as
/// tombstones. One transaction; can't be undone; recorded in person_merge.
/// </summary>
internal sealed class PersonMergeService(
    LegalDbContext db, IDataIssues dataIssues, IEnumerable<IPersonsMergedHandler> handlers, IEnumerable<IPersonRoleReferences> roles, LegalClock clock,
    ILocalities localities)
{
    /// <summary>The active Persons that may be duplicates of each other: those sharing the tax ID (of the given Person).</summary>
    public async Task<IReadOnlyList<MergeCandidate>> CandidatesAsync(Guid? personId, string? taxId, CancellationToken ct)
    {
        if (personId is { } id)
        {
            var person = await db.Persons.AsNoTracking().AsSplitQuery().FirstOrDefaultAsync(p => p.Id == id, ct);
            if (person is null)
            {
                return [];
            }

            if (person.TaxId is null)
            {
                return await DescribeAsync([person], ct);
            }

            taxId = person.TaxId;
        }

        if (string.IsNullOrWhiteSpace(taxId))
        {
            return [];
        }

        var normalized = TaxId.Normalize(taxId);
        var persons = await db.Persons.AsNoTracking().Where(p => p.TaxId == normalized && p.MergedIntoId == null).OrderBy(p => p.CreatedAt).ToListAsync(ct);
        return await DescribeAsync(persons, ct);
    }

    public async Task<Outcome<Person>> MergeAsync(MergePersons command, Actor actor, CancellationToken ct)
    {
        var mergeIds = command.MergeIds.Distinct().Where(id => id != command.KeepId).ToList();
        if (mergeIds.Count == 0)
        {
            return Outcome<Person>.Invalid("mergeIds", "required", "Choose at least one other Person to merge into the kept one.");
        }

        var all = mergeIds.Append(command.KeepId).ToList();
        var persons = await db.Persons.AsSplitQuery().Where(p => all.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        if (persons.Count != all.Count)
        {
            return Outcome<Person>.Invalid("mergeIds", "not-found", "One of these Persons does not exist.");
        }

        if (persons.Values.FirstOrDefault(p => p.MergedIntoId is not null) is { } gone)
        {
            return Outcome<Person>.Invalid("mergeIds", "already-merged", $"{gone.Name} was already merged into another Person.");
        }

        var kept = persons[command.KeepId];
        var merged = mergeIds.Select(id => persons[id]).ToList();

        // Every address is kept; the kept Person's main address stays main (or, if it has none, the first merged main one).
        var keptMain = kept.Addresses.FirstOrDefault(a => a.Main);
        var newMain = keptMain is null ? merged.SelectMany(p => p.Addresses).FirstOrDefault(a => a.Main) : null;
        var addresses = kept.ActiveAddresses.Concat(merged.SelectMany(p => p.ActiveAddresses)) // archived ones move as they are
            .Select(a => new AddressData(a.Street, a.Number, a.Complement, a.District, a.PostalCode, a.City, a.State, a.Country,
                Main: a.Id == (keptMain ?? newMain)?.Id, Id: a.Id, LegacyId: a.LegacyId, MunicipalityCode: a.MunicipalityCode, Label: a.Label))
            .ToList();
        // A User without persons.view-tax-ids sends back the masked CPF they were shown: it stands for that Person's stored one.
        var taxId = command.Person.TaxId is { } sent && persons.Values.OrderByDescending(p => p.Id == kept.Id).Select(p => p.TaxId)
            .FirstOrDefault(stored => stored is not null && stored != sent && TaxId.MaskCpf(stored) == sent) is { } restored ? restored : command.Person.TaxId;
        var identity = command.Person with { TaxId = taxId, Addresses = addresses };
        var problems = PersonValidator.Validate(identity, needsMunicipality: _ => false); // addresses move unchanged
        if (problems.Count == 0 && identity.Kind != PersonKind.Foreign && !string.IsNullOrWhiteSpace(identity.TaxId))
        {
            var normalized = TaxId.Normalize(identity.TaxId);
            var holder = await db.Persons.AsNoTracking()
                .Where(p => p.TaxId == normalized && p.MergedIntoId == null && !all.Contains(p.Id)).Select(p => p.Name).FirstOrDefaultAsync(ct);
            if (holder is not null)
            {
                problems.Add(new("person.taxId", "duplicate-tax-id", actor.FullTaxIds || TaxId.MaskCpf(normalized) == normalized
                    ? $"This tax ID belongs to {holder}, who is not part of this merge."
                    : "This CPF belongs to another Person, who is not part of this merge."));
            }
        }

        if (problems.Count > 0)
        {
            return Outcome<Person>.Invalid(problems);
        }

        var now = clock.Now;
        var previousTaxId = kept.TaxId;
        var ownContacts = kept.Emails.Select(e => e.Id).Concat(kept.Phones.Select(p => p.Id)).Concat(kept.SocialProfiles.Select(p => p.Id)).ToHashSet();
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            kept.SetIdentity(identity, actor.Login, now);
            foreach (var person in merged)
            {
                db.PersonMerges.Add(PersonMerge.Record(kept, person, actor.Login, now));
                person.MergeInto(kept, actor.Login, now);
            }

            foreach (var client in await db.Clients.Where(c => mergeIds.Contains(c.PersonId)).ToListAsync(ct))
            {
                client.MoveTo(kept, actor.Login, now);
            }

            await db.SaveChangesAsync(ct);
            await MoveAddressesAsync(kept, mergeIds, keptMain is null ? newMain?.Id : null, ct);
            await MoveContactPointsAsync(kept, mergeIds, ct);

            // The Contact Points moved with SQL: read the kept Person again rather than trust the tracked copy. Its main e-mail
            // and phone are the values chosen on the merge screen, when it has them (ADR-0035 §6: Contact Points move unchanged).
            db.ChangeTracker.Clear();
            kept = await db.Persons.AsSplitQuery().FirstAsync(p => p.Id == command.KeepId, ct);
            kept.ArchiveDuplicates(ownContacts, now); // the kept Person's own stay; identical moved ones are archived
            kept.ChooseMainContacts(command.Person.Email, command.Person.Phone);
            try
            {
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            catch (Exception e) when (OneMainContactPoint.Refused(e))
            {
                return Outcome<Person>.Invalid("person", "contact-points-changed", "These Persons' contacts changed during the merge. Try again.");
            }
        }

        // A merged Person's addresses move to the kept one, so an address still without a Municipality takes its open
        // unknown-municipality issue along (ADR-0032); every other issue of a tombstone is settled by the merge.
        var movedWithoutMunicipality = new List<DataIssueView>();
        foreach (var person in merged)
        {
            movedWithoutMunicipality.AddRange((await dataIssues.ForRecordAsync(LegalDataIssues.Person, person.Id, ct))
                .Where(i => i.Code == LegalDataIssues.UnknownMunicipality && i.Status == DataIssueStatus.Open));
            await dataIssues.ResolveAsync(LegalDataIssues.Person, person.Id, null, actor.Login, ct);
        }

        if (movedWithoutMunicipality.Count > 0 && kept.ActiveAddresses.Any(a => a.Country == "BR" && a.MunicipalityCode is null))
        {
            var own = (await dataIssues.ForRecordAsync(LegalDataIssues.Person, kept.Id, ct))
                .Where(i => i.Code == LegalDataIssues.UnknownMunicipality && i.Status == DataIssueStatus.Open).ToList();
            var raised = own.Concat(movedWithoutMunicipality).ToList();
            await dataIssues.RaiseMigrationIssueAsync(new DataIssueInput(LegalDataIssues.Person, kept.Id, LegalDataIssues.UnknownMunicipality,
                JoinValues(raised.Select(i => i.LegacyId), 400), JoinValues(raised.Select(i => i.LegacyValue), 2000)), ct);
        }

        await LegalDataIssues.ResolveAfterPersonSaveAsync(dataIssues, db, kept, previousTaxId, actor.Login, ct);
        foreach (var handler in handlers)
        {
            await handler.OnPersonsMergedAsync(kept.Id, mergeIds, ct);
        }

        return Outcome<Person>.Ok(kept);
    }

    /// <summary>Legacy ids or values of several issues joined into one, within the column's length.</summary>
    private static string? JoinValues(IEnumerable<string?> values, int max) =>
        string.Join("; ", values.OfType<string>().Distinct(StringComparer.Ordinal)) is { Length: > 0 } joined ? joined[..Math.Min(joined.Length, max)] : null;

    /// <summary>Addresses are owned by their Person; EF can't move one to another owner, so they move with SQL (values as parameters).</summary>
    private async Task MoveAddressesAsync(Person kept, IReadOnlyList<Guid> mergeIds, Guid? newMainId, CancellationToken ct)
    {
        var oracle = db.IsOracle();
        foreach (var mergedId in mergeIds)
        {
            await db.Database.ExecuteSqlRawAsync(oracle ? OracleMoveAddresses : MoveAddresses, [kept.Id, false, mergedId], ct);
        }

        if (newMainId is { } mainId)
        {
            await db.Database.ExecuteSqlRawAsync(oracle ? OracleSetMain : SetMain, [true, mainId], ct);
        }
    }

    /// <summary>E-mails, phones and Social Profiles move with their ids, never main (the kept Person's stay main), like addresses.</summary>
    private async Task MoveContactPointsAsync(Person kept, IReadOnlyList<Guid> mergeIds, CancellationToken ct)
    {
        var oracle = db.IsOracle();
        foreach (var table in new[] { "person_email", "person_phone", "person_social_profile" })
        {
            var sql = oracle
                ? $"UPDATE {table.ToUpperInvariant()} SET PERSON_ID = {{0}}, MAIN = {{1}} WHERE PERSON_ID = {{2}}"
                : $"UPDATE {table} SET person_id = {{0}}, main = {{1}} WHERE person_id = {{2}}";
            foreach (var mergedId in mergeIds)
            {
                await db.Database.ExecuteSqlRawAsync(sql, [kept.Id, false, mergedId], ct);
            }
        }
    }

    private const string MoveAddresses = "UPDATE person_address SET person_id = {0}, main = {1} WHERE person_id = {2}";
    private const string OracleMoveAddresses = "UPDATE PERSON_ADDRESS SET PERSON_ID = {0}, MAIN = {1} WHERE PERSON_ID = {2}";
    private const string SetMain = "UPDATE person_address SET main = {0} WHERE id = {1}";
    private const string OracleSetMain = "UPDATE PERSON_ADDRESS SET MAIN = {0} WHERE ID = {1}";

    private async Task<IReadOnlyList<MergeCandidate>> DescribeAsync(IReadOnlyList<Person> persons, CancellationToken ct)
    {
        var ids = persons.Select(p => p.Id).ToList();
        var clients = await db.Clients.AsNoTracking().Where(c => ids.Contains(c.PersonId)).Select(c => new { c.PersonId, c.Id, c.Code }).ToListAsync(ct);
        // How many Billing Arrangements each pays (ADR-0045 §4): Billing answers; the handlers move them after the merge.
        var payors = new Dictionary<Guid, int>();
        foreach (var role in roles)
        {
            foreach (var (person, count) in await role.PayorCountsAsync(ids, ct))
            {
                payors[person] = payors.GetValueOrDefault(person) + count;
            }
        }
        var municipalities = await AddressRules.MunicipalitiesOfAsync(localities, persons.SelectMany(p => p.Addresses), ct);
        return persons.Select(p => new MergeCandidate(
            p.Id, p.Kind, p.Name, p.TradeName, p.TaxId, p.StateRegistration, p.MunicipalRegistration, p.Email, p.Phone, p.LegacyId,
            p.ActiveAddresses.Select(a => MergeAddress.From(a, municipalities)).ToList(),
            clients.Where(c => c.PersonId == p.Id).OrderBy(c => c.Code).Select(c => new MergeClient(c.Id, c.Code)).ToList(),
            payors.GetValueOrDefault(p.Id), p.OpenDataIssues)).ToList();
    }
}

public sealed record MergePersons(Guid KeepId, IReadOnlyList<Guid> MergeIds, PersonData Person);

public sealed record MergeCandidate(
    Guid Id, PersonKind Kind, string Name, string? TradeName, string? TaxId, string? StateRegistration, string? MunicipalRegistration,
    string? Email, string? Phone, string? LegacyId, IReadOnlyList<MergeAddress> Addresses, IReadOnlyList<MergeClient> Clients, int PayorOf, int OpenIssues);

/// <summary>An address as the merge screen shows it: a Brazilian address's city and state are its Municipality's.</summary>
public sealed record MergeAddress(Guid Id, string Street, string? Number, string? District, string? City, string? State, string Country, bool Main, string? MunicipalityCode)
{
    public static MergeAddress From(Address a, IReadOnlyDictionary<string, MunicipalityView> municipalities)
    {
        var m = a.MunicipalityCode is { } code ? municipalities.GetValueOrDefault(code) : null;
        return new(a.Id, a.Street, a.Number, a.District, m?.Name ?? a.City, m?.Uf ?? a.State, a.Country, a.Main, a.MunicipalityCode);
    }
}

public sealed record MergeClient(Guid Id, string Code);
